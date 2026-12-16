using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Auth;

[AllowAnonymous]
public sealed class ConfirmModel(AccountService accounts, SignInManager<AppUser> signIn) : PageModel
{
    public string? Token { get; private set; }

    public string? Email { get; private set; }

    public async Task OnGetAsync(string? token)
    {
        Token = token;
        Email = (await accounts.EmailLinkAsync(token))?.PendingEmail;
    }

    public async Task<IActionResult> OnPostAsync([FromForm] string? token)
    {
        var user = await accounts.EmailLinkAsync(token);

        if (user == null)
        {
            return Page();
        }

        Token = token;
        Email = user.PendingEmail;

        var result = await accounts.ConfirmEmailAsync(user);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError("", error.Description);
            }

            return Page();
        }

        await signIn.SignOutAsync();

        TempData["AccountStatus"] = "Email confirmed. Sign in with your new address.";

        return RedirectToPage("Login");
    }
}
