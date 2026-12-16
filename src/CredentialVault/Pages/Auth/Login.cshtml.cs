using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Auth;

[AllowAnonymous]
public sealed class LoginModel(LoginService login, RememberedEmail rememberedEmail) : PageModel
{
    public DateTimeOffset? LockedUntil { get; private set; }

    public bool Idle { get; private set; }

    public string? Email { get; private set; }

    public bool RememberEmail { get; private set; }

    public bool HasSavedEmail { get; private set; }

    public IActionResult OnGet(bool idle)
    {
        Idle = idle;
        Email = rememberedEmail.Read(Request);
        HasSavedEmail = Email != null;
        RememberEmail = HasSavedEmail;

        return User.Identity?.IsAuthenticated == true ? RedirectToPage("/Index") : Page();
    }

    public IActionResult OnPostForgetEmail()
    {
        rememberedEmail.Set(HttpContext, null);

        return new NoContentResult();
    }

    public async Task<IActionResult> OnPostAsync(
        [FromForm] string? email,
        [FromForm] string? password,
        [FromForm] bool rememberEmail)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToPage("/Index");
        }

        Email = email;
        RememberEmail = rememberEmail;
        HasSavedEmail = rememberedEmail.Read(Request) != null;

        if (!AccountService.ValidEmail(email))
        {
            ModelState.AddModelError(nameof(email), "Enter a valid email address.");
        }

        if (string.IsNullOrEmpty(password))
        {
            ModelState.AddModelError(nameof(password), "Enter your password.");
        }

        if (!ModelState.IsValid || email == null || password == null)
        {
            return Page();
        }

        var result = await login.PasswordAsync(email, password, rememberEmail);

        if (result.Error != null)
        {
            LockedUntil = result.LockedUntil;
            ModelState.AddModelError("", result.Error);

            return Page();
        }

        return RedirectToPage(result.NeedsVerification ? "/Auth/Verify" : "/Index");
    }
}
