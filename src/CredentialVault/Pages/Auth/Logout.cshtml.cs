using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Auth;

[Authorize]
public sealed class LogoutModel(
    SignInManager<AppUser> signIn,
    UserManager<AppUser> users,
    AuditLog audit) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Index");

    public Task<IActionResult> OnPostAsync() => EndAsync(idle: false);

    public Task<IActionResult> OnPostIdleAsync() => EndAsync(idle: true);

    public async Task<IActionResult> OnPostKeepAliveAsync()
    {
        var user = await users.GetUserAsync(User);

        if (user == null || user.IsDisabled || user.DeletedDate != null)
        {
            return Unauthorized();
        }

        await signIn.RefreshSignInAsync(user);

        return new NoContentResult();
    }

    private async Task<IActionResult> EndAsync(bool idle)
    {
        await audit.RecordSessionAsync(idle ? "Signed out for inactivity" : "Signed out");

        await signIn.SignOutAsync();

        return RedirectToPage("Login", new { idle });
    }
}
