using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Auth;

[AllowAnonymous]
public sealed class ForgotPasswordModel(AccountService accounts) : PageModel
{
    public async Task<IActionResult> OnPostAsync([FromForm] string? email)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToPage("/Account");
        }

        if (!AccountService.ValidEmail(email))
        {
            ModelState.AddModelError(nameof(email), "Enter a valid email address.");

            return Page();
        }

        await accounts.RecoverAsync(email);

        TempData["AccountStatus"] = "If this account is eligible, we'll email a password reset link or a new invitation.";

        return RedirectToPage("Login");
    }
}
