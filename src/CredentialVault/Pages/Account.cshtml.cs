using CredentialVault.Pages.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages;

[Authorize]
public sealed class AccountModel(
    AccountService accounts,
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    AuditLog audit,
    AuditQueries queries) : PageModel
{
    public AccountProfile Profile { get; private set; } = null!;

    public AuditEvent? LastSession { get; private set; }

    public bool Remembered { get; private set; }

    public bool IsAdmin { get; private set; }

    public IReadOnlyList<AuditEvent> Activity { get; private set; } = [];

    private async Task<AppUser> CurrentAsync()
    {
        return await users.GetUserAsync(User) ?? throw new InvalidOperationException("Account unavailable.");
    }

    public async Task OnGetAsync()
    {
        var user = await CurrentAsync();

        Profile = new AccountProfile(
            user.DisplayName,
            user.Email ?? throw new InvalidOperationException("Missing account email."),
            user.PendingEmail,
            user.LastSignIn);

        Remembered = await signIn.IsTwoFactorClientRememberedAsync(user);

        IsAdmin = await users.IsInRoleAsync(user, "Admin");

        (Activity, LastSession) = await queries.MyActivityAsync();
    }

    public async Task<IActionResult> OnPostNameAsync([FromForm] string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 200)
        {
            ModelState.AddModelError(nameof(displayName), "Enter a display name of up to 200 characters.");

            return await InvalidAsync();
        }

        var user = await CurrentAsync();

        var result = await accounts.ChangeDisplayNameAsync(user, displayName);

        if (!result.Succeeded)
        {
            TempData["DisplayName"] = displayName;

            return Error("NameError", result);
        }

        await signIn.RefreshSignInAsync(user);

        return Success("Display name changed.");
    }

    public async Task<IActionResult> OnPostEmailAsync(
        [FromForm] string? newEmail,
        [FromForm] string? currentPassword)
    {
        var user = await CurrentAsync();

        var result = await accounts.RequestEmailChangeAsync(user, newEmail ?? "", currentPassword);

        if (result.Succeeded)
        {
            return Success("Check your new address for the confirmation link.");
        }

        foreach (var error in result.Errors)
        {
            if (error.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
            {
                ModelState.AddModelError("emailPassword", error.Description);
            }
            else if (error.Code is nameof(IdentityErrorDescriber.InvalidEmail) or nameof(IdentityErrorDescriber.DuplicateEmail))
            {
                ModelState.AddModelError(nameof(newEmail), error.Description);
            }
            else
            {
                TempData["NewEmail"] = newEmail;

                return Error("EmailError", result);
            }
        }

        return await InvalidAsync();
    }

    public async Task<IActionResult> OnPostCancelAsync()
    {
        var user = await CurrentAsync();

        var result = await accounts.CancelEmailChangeAsync(user);

        if (!result.Succeeded)
        {
            return Error("CancelError", result);
        }

        return Success("Email change canceled.");
    }

    public async Task<IActionResult> OnPostPasswordAsync(
        [FromForm] string? currentPassword,
        [FromForm] string? newPassword,
        [FromForm] string? confirmPassword)
    {
        if (string.IsNullOrEmpty(currentPassword))
        {
            ModelState.AddModelError(nameof(currentPassword), "Enter your current password.");
        }

        PasswordFeedback.Validate(ModelState, newPassword, confirmPassword);

        if (!ModelState.IsValid || currentPassword == null || newPassword == null)
        {
            return await InvalidAsync();
        }

        var user = await CurrentAsync();

        var result = await accounts.ChangePasswordAsync(user, currentPassword, newPassword);

        if (!result.Succeeded)
        {
            PasswordFeedback.AddErrors(ModelState, result);

            return await InvalidAsync();
        }

        await signIn.RefreshSignInAsync(user);

        return Success("Password changed. Your other devices have been signed out.");
    }

    public async Task<IActionResult> OnPostForgetAsync()
    {
        await signIn.ForgetTwoFactorClientAsync();

        await audit.RecordSessionAsync("Device forgotten");

        return Success("This device will be asked for a code next time.");
    }

    public async Task<IActionResult> OnPostRevokeAsync()
    {
        var result = await accounts.RevokeAsync(await CurrentAsync());

        if (!result.Succeeded)
        {
            return Error("RevokeError", result);
        }

        await signIn.ForgetTwoFactorClientAsync();

        await signIn.SignOutAsync();

        TempData["Success"] = "You were signed out everywhere.";

        return RedirectToPage("/Auth/Login");
    }

    private async Task<PageResult> InvalidAsync()
    {
        await OnGetAsync();

        return Page();
    }

    private RedirectToPageResult Error(string key, IdentityResult result)
    {
        TempData[key] = string.Join(" ", result.Errors.Select(error => error.Description));

        return RedirectToPage();
    }

    private RedirectToPageResult Success(string message)
    {
        TempData["Success"] = message;

        return RedirectToPage();
    }
}
