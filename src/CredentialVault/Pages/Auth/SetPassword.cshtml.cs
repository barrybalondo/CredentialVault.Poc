using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Auth;

[AllowAnonymous]
public sealed class SetPasswordModel(AccountService accounts, SignInManager<AppUser> signIn) : PageModel
{
    public string? Token { get; private set; }

    public string? Email { get; private set; }

    public async Task OnGetAsync(string? token)
    {
        Token = token;
        Email = (await accounts.PasswordLinkAsync(token))?.Email;
    }

    public async Task<IActionResult> OnPostAsync(
        [FromForm] string? token,
        [FromForm] string? newPassword,
        [FromForm] string? confirmPassword)
    {
        var user = await accounts.PasswordLinkAsync(token);

        if (user == null)
        {
            return Page();
        }

        Token = token;
        Email = user.Email;

        PasswordFeedback.Validate(ModelState, newPassword, confirmPassword);

        if (!ModelState.IsValid || string.IsNullOrEmpty(newPassword))
        {
            return Page();
        }

        var result = await accounts.SetPasswordAsync(user, newPassword);

        if (!result.Succeeded)
        {
            PasswordFeedback.AddErrors(ModelState, result);

            return Page();
        }

        await signIn.SignOutAsync();

        TempData["AccountStatus"] = "Password saved. Sign in with your new password.";

        return RedirectToPage("Login");
    }
}
