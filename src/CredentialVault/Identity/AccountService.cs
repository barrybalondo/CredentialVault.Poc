using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;

namespace CredentialVault;

public sealed class AccountService(
    UserManager<AppUser> users,
    VaultDb db,
    AuditLog audit,
    AccountMail mail,
    MailThrottle throttle,
    AccountLinks links,
    TimeProvider clock,
    IHttpContextAccessor httpContextAccessor)
{
    private const string Throttled = "Too many requests. Please try again later.";

    private const string DeliveryFailed = "Email delivery failed. Please try again later.";

    private string IpAddress => httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString() ?? "bootstrap";

    private bool SignedIn => httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true;

    private Task<AppUser?> LoadAsync(Guid id) => users.FindByIdAsync(id.ToString());

    private async Task<string> ActorNameAsync()
    {
        if (!SignedIn)
        {
            return "Credential Vault";
        }

        var actor = await users.GetUserAsync(httpContextAccessor.HttpContext!.User);

        return actor?.DisplayName ?? throw new InvalidOperationException("Missing authenticated account.");
    }

    internal static bool ValidEmail(string? email)
    {
        return email is { Length: > 0 and <= 256 }
            && new EmailAddressAttribute().IsValid(email)
            && System.Net.Mail.MailAddress.TryCreate(email, out var address)
            && email == address.Address;
    }

    private static IdentityResult Failed(string message, string code = "")
    {
        return IdentityResult.Failed(new IdentityError { Code = code, Description = message });
    }

    private async Task<IdentityResult> RecordAsync(
        string category,
        string action,
        AppUser user,
        string? failure = null,
        bool self = false)
    {
        audit.Add(
            category: category,
            action: action,
            targetType: "User",
            targetId: user.Id,
            targetName: user.DisplayName,
            failure: failure,
            actor: self ? user : null);

        await db.SaveChangesAsync();

        return failure == null ? IdentityResult.Success : Failed(failure);
    }

    public async Task<IdentityResult> InviteAsync(string email, bool admin)
    {
        if (!SignedIn || !Guid.TryParse(users.GetUserId(httpContextAccessor.HttpContext!.User), out var creator))
        {
            return Failed("Sign in before inviting a user.");
        }

        if (!ValidEmail(email))
        {
            return Failed("Enter a valid email address.", nameof(IdentityErrorDescriber.InvalidEmail));
        }

        if (await users.FindByEmailAsync(email) != null)
        {
            return Failed("An account with this email already exists.", nameof(IdentityErrorDescriber.DuplicateEmail));
        }

        var user = new AppUser
        {
            Email = email,
            UserName = email,
            DisplayName = email[..Math.Min(200, email.IndexOf('@'))],
            InvitedDate = clock.GetUtcNow().UtcDateTime,
            TwoFactorEnabled = true
        };

        if (!throttle.Allow("Invite", email, IpAddress))
        {
            return await RecordAsync("Admin", "User invited", user, failure: Throttled);
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        var result = await users.CreateAsync(user);

        if (!result.Succeeded)
        {
            return result;
        }

        if (admin)
        {
            result = await users.AddToRoleAsync(user, "Admin");

            if (!result.Succeeded)
            {
                return result;
            }
        }

        db.Vaults.Add(new Vault
        {
            Name = "My vault",
            OwnerUserId = user.Id,
            CreatedDate = user.InvitedDate.Value,
            CreatedByUserId = creator
        });

        if (!await SendInviteAsync(user))
        {
            await transaction.RollbackAsync();

            db.ChangeTracker.Clear();

            return await RecordAsync("Admin", "User invited", user, failure: DeliveryFailed);
        }

        await RecordAsync("Admin", "User invited", user);

        await transaction.CommitAsync();

        return IdentityResult.Success;
    }

    public async Task RecoverAsync(string? email)
    {
        var user = email is { Length: > 0 and <= 256 } ? await users.FindByEmailAsync(email) : null;

        if (user == null)
        {
            audit.Add("SignIn", "Password reset requested", failure: "Account unavailable");

            await db.SaveChangesAsync();

            return;
        }

        if (user.EmailConfirmed)
        {
            await ResetAsync(user);

            return;
        }

        await ResendInviteAsync(user);
    }

    public async Task<IdentityResult> ResendInviteAsync(AppUser user)
    {
        var startup = httpContextAccessor.HttpContext == null;
        var category = SignedIn || startup ? "Admin" : "SignIn";
        var action = startup ? "User invited" : "Invite resent";

        if (user.EmailConfirmed
            || user.IsDisabled
            || user.DeletedDate != null
            || user.PasswordHash != null
            || !ValidEmail(user.Email)
            || (user.InvitedDate == null && !await users.IsInRoleAsync(user, "Admin")))
        {
            return await RecordAsync(category, action, user, failure: "This account cannot receive an invitation.");
        }

        if (!throttle.Allow("Invite", user.Email!, IpAddress))
        {
            return await RecordAsync(category, action, user, failure: Throttled);
        }

        // Identity saves the new stamp immediately. An admin action already owns a transaction,
        // while startup and anonymous requests need their own to preserve the prior link on refusal.
        await using var transaction = db.Database.CurrentTransaction == null
            ? await db.Database.BeginTransactionAsync()
            : null;

        user.InvitedDate = clock.GetUtcNow().UtcDateTime;

        var result = await users.UpdateSecurityStampAsync(user);

        if (!result.Succeeded || !await SendInviteAsync(user))
        {
            var failure = result.Succeeded ? DeliveryFailed : "Account changed";

            if (transaction == null)
            {
                return Failed(failure);
            }

            await transaction.RollbackAsync();

            await db.Entry(user).ReloadAsync();

            return await RecordAsync(category, action, user, failure: failure);
        }

        await RecordAsync(category, action, user);

        if (transaction != null)
        {
            await transaction.CommitAsync();
        }

        return IdentityResult.Success;
    }

    private async Task<bool> SendInviteAsync(AppUser user)
    {
        var values = new Dictionary<string, string>
        {
            ["SetPasswordUrl"] = mail.Link("SetPassword", links.Issue(user, AccountLinkType.Invite)),
            ["InvitedBy"] = await ActorNameAsync(),
            ["ExpiryHours"] = AccountLinks.LifetimeHours(AccountLinkType.Invite).ToString()
        };

        return await mail.SendAsync(user, "Invite", values);
    }

    public async Task<IdentityResult> ResetAsync(AppUser user)
    {
        var category = SignedIn ? "Admin" : "SignIn";
        var action = SignedIn ? "Reset link sent" : "Password reset requested";

        if (!user.EmailConfirmed || user.IsDisabled || user.DeletedDate != null || !ValidEmail(user.Email))
        {
            return await RecordAsync(category, action, user, failure: "Account unavailable");
        }

        if (!throttle.Allow("Reset", user.Email!, IpAddress))
        {
            return await RecordAsync(category, action, user, failure: Throttled);
        }

        var values = new Dictionary<string, string>
        {
            ["ResetUrl"] = mail.Link("SetPassword", links.Issue(user, AccountLinkType.Reset)),
            ["RequestedBy"] = SignedIn ? $"{await ActorNameAsync()} (admin)" : "you",
            ["ExpiryHours"] = AccountLinks.LifetimeHours(AccountLinkType.Reset).ToString()
        };

        var sent = await mail.SendAsync(user, "ResetPassword", values);

        return await RecordAsync(category, action, user, failure: sent ? null : DeliveryFailed);
    }

    public async Task<AppUser?> PasswordLinkAsync(string? token)
    {
        return await links.ResolveAsync(token, AccountLinkType.Invite, LoadAsync)
            ?? await links.ResolveAsync(token, AccountLinkType.Reset, LoadAsync);
    }

    public async Task<IdentityResult> SetPasswordAsync(AppUser user, string password)
    {
        // Identity compares and rotates its concurrency stamp in the UPDATE. Only one
        // concurrent redemption can succeed. Keep the audit record in the same transaction.
        await using var transaction = await db.Database.BeginTransactionAsync();

        var invite = !user.EmailConfirmed;

        user.EmailConfirmed = true;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        user.PasswordChanged = clock.GetUtcNow().UtcDateTime;
        user.PendingEmail = null;

        var result = invite
            ? await users.AddPasswordAsync(user, password)
            : await users.ResetPasswordAsync(
                user,
                await users.GeneratePasswordResetTokenAsync(user),
                password);

        if (!result.Succeeded)
        {
            await db.Entry(user).ReloadAsync();

            return result;
        }

        await RecordAsync(
            "SignIn",
            invite ? "Invite accepted" : "Password reset completed",
            user,
            self: true);

        await transaction.CommitAsync();

        return IdentityResult.Success;
    }

    public async Task<IdentityResult> ChangePasswordAsync(AppUser user, string currentPassword, string newPassword)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        user.PasswordChanged = clock.GetUtcNow().UtcDateTime;
        user.PendingEmail = null;

        var result = await users.ChangePasswordAsync(user, currentPassword, newPassword);

        if (!result.Succeeded)
        {
            await transaction.RollbackAsync();

            db.ChangeTracker.Clear();

            await RecordAsync("SignIn", "Password changed", user, failure: "Password change rejected");

            return result;
        }

        await RecordAsync("SignIn", "Password changed", user);

        await transaction.CommitAsync();

        return result;
    }

    public Task<IdentityResult> ChangeDisplayNameAsync(AppUser user, string displayName)
    {
        audit.Add(
            category: "SignIn",
            action: "Display name changed",
            targetType: "User",
            targetId: user.Id,
            targetName: user.DisplayName);

        user.DisplayName = displayName;

        return users.UpdateAsync(user);
    }

    public Task<IdentityResult> CancelEmailChangeAsync(AppUser user)
    {
        audit.Add(
            category: "SignIn",
            action: "Email change canceled",
            targetType: "User",
            targetId: user.Id,
            targetName: user.DisplayName);

        user.PendingEmail = null;

        return users.RemoveAuthenticationTokenAsync(user, "Vault", "PendingEmail");
    }

    public async Task<IdentityResult> RequestEmailChangeAsync(AppUser user, string email, string? currentPassword)
    {
        if (string.IsNullOrWhiteSpace(currentPassword) || !await users.CheckPasswordAsync(user, currentPassword))
        {
            await RecordAsync("SignIn", "Email change requested", user, failure: "Wrong password");

            return Failed("The current password is incorrect.", nameof(IdentityErrorDescriber.PasswordMismatch));
        }

        return await ChangeEmailAsync(user, email);
    }

    private static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public async Task<IdentityResult> ChangeEmailAsync(AppUser user, string email)
    {
        if (!ValidEmail(email) || !user.EmailConfirmed || user.IsDisabled || user.DeletedDate != null)
        {
            return Failed("Use an active account and a valid new email address.", nameof(IdentityErrorDescriber.InvalidEmail));
        }

        if (await users.FindByEmailAsync(email) != null)
        {
            return Failed("An account with this email already exists.", nameof(IdentityErrorDescriber.DuplicateEmail));
        }

        if (!throttle.Allow("EmailChange", user.Email!, IpAddress))
        {
            return await RecordAsync("SignIn", "Email change requested", user, failure: Throttled);
        }

        var token = links.Issue(user, AccountLinkType.EmailChange);
        var confirmation = new Dictionary<string, string>
        {
            ["ConfirmUrl"] = mail.Link("Confirm", token),
            ["ExpiryHours"] = AccountLinks.LifetimeHours(AccountLinkType.EmailChange).ToString(),
            ["OldEmail"] = user.Email!
        };

        var notice = new Dictionary<string, string> { ["NewEmail"] = email };

        var notified = await mail.SendAsync(user, "EmailChangeNotice", notice);

        if (!notified || !await mail.SendAsync(user, "ConfirmNewEmail", confirmation, recipient: email))
        {
            return await RecordAsync("SignIn", "Email change requested", user, failure: DeliveryFailed);
        }

        // A fresh fingerprint keeps canceled links invalid even when the address is requested again.
        await using var transaction = db.Database.CurrentTransaction == null
            ? await db.Database.BeginTransactionAsync()
            : null;

        user.PendingEmail = email;

        var result = await users.SetAuthenticationTokenAsync(
            user,
            loginProvider: "Vault",
            tokenName: "PendingEmail",
            tokenValue: Digest(token));

        if (!result.Succeeded)
        {
            return result;
        }

        await RecordAsync("SignIn", "Email change requested", user);

        if (transaction != null)
        {
            await transaction.CommitAsync();
        }

        return result;
    }

    public async Task<AppUser?> EmailLinkAsync(string? token)
    {
        var user = await links.ResolveAsync(token, AccountLinkType.EmailChange, LoadAsync);

        if (user?.PendingEmail == null
            || await users.GetAuthenticationTokenAsync(user, "Vault", "PendingEmail") != Digest(token!))
        {
            return null;
        }

        return user;
    }

    public async Task<IdentityResult> ConfirmEmailAsync(AppUser user)
    {
        var email = user.PendingEmail ?? throw new InvalidOperationException("Missing pending email.");

        if (await users.FindByEmailAsync(email) != null)
        {
            return Failed("This email address is already taken. Request another change in Account settings.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        user.UserName = email;
        user.PendingEmail = null;

        var result = await users.ChangeEmailAsync(
            user,
            email,
            await users.GenerateChangeEmailTokenAsync(user, email));

        if (result.Succeeded)
        {
            await RecordAsync("SignIn", "Email change confirmed", user, self: true);

            await transaction.CommitAsync();
        }

        return result;
    }

    public async Task<IdentityResult> RevokeAsync(AppUser user)
    {
        user.PendingEmail = null;

        audit.Add(
            category: "SignIn",
            action: "Signed out everywhere",
            targetType: "User",
            targetId: user.Id,
            targetName: user.DisplayName);

        return await users.UpdateSecurityStampAsync(user);
    }
}
