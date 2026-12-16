using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;

namespace CredentialVault;

public sealed class LoginService(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    SignInChallenges challenges,
    RememberedEmail rememberedEmail,
    MailThrottle throttle,
    AccountMail mail,
    AuditLog audit,
    VaultDb db,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider clock)
{
    private const string Cookie = "__Host-VaultChallenge";

    private HttpContext Http => httpContextAccessor.HttpContext!;

    private Guid ChallengeId => Guid.TryParse(Http.Request.Cookies[Cookie], out var id) ? id : Guid.Empty;

    private async Task RecordAsync(AppUser? user, string action, string? failure = null)
    {
        audit.Add(
            category: "SignIn",
            action: action,
            targetType: "User",
            targetId: user?.Id,
            targetName: user?.DisplayName,
            actor: user,
            failure: failure);

        await db.SaveChangesAsync();
    }

    private async Task<LoginResult> FailAsync(
        AppUser user,
        string reason,
        string message,
        bool invalidCode = false)
    {
        var result = await users.AccessFailedAsync(user);

        DateTimeOffset? lockedUntil = null;

        if (result.Succeeded && await users.IsLockedOutAsync(user))
        {
            lockedUntil = user.LockoutEnd;

            audit.Add(
                category: "SignIn",
                action: "Account locked",
                targetType: "User",
                targetId: user.Id,
                targetName: user.DisplayName,
                actor: user,
                failure: reason);
        }

        await RecordAsync(user, "Sign-in failed", reason);

        return new LoginResult(message, lockedUntil, invalidCode: invalidCode);
    }

    public async Task<LoginResult> PasswordAsync(string email, string password, bool rememberEmail)
    {
        const string invalid = "The email or password is incorrect.";

        var user = await users.FindByEmailAsync(email);

        if (user == null || !user.EmailConfirmed || user.IsDisabled || user.DeletedDate != null)
        {
            await RecordAsync(user, "Sign-in failed", "Invalid credentials");

            return new LoginResult(invalid);
        }

        if (await users.IsLockedOutAsync(user))
        {
            await RecordAsync(user, "Sign-in failed", "Account locked");

            return new LoginResult(invalid, user.LockoutEnd);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            return await FailAsync(user, reason: "Wrong password", message: invalid);
        }

        if (await signIn.IsTwoFactorClientRememberedAsync(user))
        {
            return await CompleteAsync(user, rememberDevice: false, rememberEmail);
        }

        return await SendCodeAsync(user, rememberEmail);
    }

    public async Task<(AppUser? User, DateTimeOffset? LockedUntil)> PendingAsync()
    {
        var id = challenges.UserId(ChallengeId);

        if (id == null)
        {
            return (null, null);
        }

        var user = await users.FindByIdAsync(id.Value.ToString());

        if (user == null
            || user.IsDisabled
            || user.DeletedDate != null
            || !user.EmailConfirmed
            || challenges.Find(ChallengeId, user) == null)
        {
            return (null, null);
        }

        if (await users.IsLockedOutAsync(user))
        {
            return (null, user.LockoutEnd);
        }

        return (user, null);
    }

    public Task<LoginResult> ResendCodeAsync(AppUser user)
    {
        var challenge = challenges.Find(ChallengeId, user);

        return challenge == null
            ? Task.FromResult(new LoginResult("Please sign in again to request a new code."))
            : SendCodeAsync(user, challenge.RememberEmail);
    }

    private async Task<LoginResult> SendCodeAsync(AppUser user, bool rememberEmail)
    {
        if (!throttle.Allow("Code", user.Email!, Http.Connection.RemoteIpAddress?.ToString() ?? "local"))
        {
            await RecordAsync(user, "Code sent", "Rate limited");

            return new LoginResult(
                "Please wait 30 seconds between requests. Up to five codes may be requested in 15 minutes.");
        }

        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var values = new Dictionary<string, string>
        {
            ["Code"] = code,
            ["ExpiryMinutes"] = SignInChallenges.LifetimeMinutes.ToString()
        };

        var sent = await mail.SendAsync(user, "VerificationCode", values);

        await RecordAsync(user, "Code sent", sent ? null : "Email delivery failed");

        if (!sent)
        {
            return new LoginResult("We couldn't send a verification code. Please try again later.");
        }

        var id = challenges.Issue(user, code, rememberEmail);
        var options = new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            Path = "/",
            SameSite = SameSiteMode.Strict,
            MaxAge = TimeSpan.FromMinutes(15)
        };

        Http.Response.Cookies.Append(Cookie, id.ToString(), options);

        return new LoginResult(needsVerification: true);
    }

    public async Task<LoginResult> VerifyAsync(AppUser user, string code, bool rememberDevice)
    {
        var challenge = challenges.Consume(ChallengeId, user, code);

        if (challenge == null)
        {
            return await FailAsync(
                user,
                reason: "Wrong or expired code",
                message: "This code is incorrect or expired. Try again or request a new code.",
                invalidCode: true);
        }

        return await CompleteAsync(user, rememberDevice, challenge.RememberEmail);
    }

    private async Task<LoginResult> CompleteAsync(AppUser user, bool rememberDevice, bool rememberEmail)
    {
        user.LastSignIn = clock.GetUtcNow().UtcDateTime;
        user.AccessFailedCount = 0;

        var result = await users.UpdateAsync(user);

        if (!result.Succeeded)
        {
            await RecordAsync(user, "Sign-in failed", "Account changed");

            return new LoginResult("Your account changed. Please sign in again.");
        }

        await RecordAsync(user, "Signed in");

        Http.Response.Cookies.Delete(Cookie, new CookieOptions { Secure = true, Path = "/" });

        if (rememberDevice)
        {
            await signIn.RememberTwoFactorClientAsync(user);
        }

        await signIn.SignInAsync(user, isPersistent: false);
        rememberedEmail.Set(Http, rememberEmail ? user.Email : null);

        return new LoginResult();
    }
}
