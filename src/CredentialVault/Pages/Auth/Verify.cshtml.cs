using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Auth;

[AllowAnonymous]
public sealed class VerifyModel(LoginService login) : PageModel
{
    public DateTimeOffset? LockedUntil { get; private set; }

    public bool RememberDevice { get; private set; }

    public string MaskedEmail { get; private set; } = "";

    public Task<IActionResult> OnGetAsync() => HandleAsync(null);

    public Task<IActionResult> OnPostResendAsync() => HandleAsync(login.ResendCodeAsync);

    public Task<IActionResult> OnPostAsync([FromForm] string? code, [FromForm] bool rememberDevice)
    {
        RememberDevice = rememberDevice;

        return HandleAsync(user => login.VerifyAsync(user, code ?? "", rememberDevice));
    }

    private async Task<IActionResult> HandleAsync(Func<AppUser, Task<LoginResult>>? action)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToPage("/Index");
        }

        var (user, lockedUntil) = await login.PendingAsync();

        if (user == null)
        {
            LockedUntil = lockedUntil;

            return LockedUntil == null ? RedirectToPage("Login") : Page();
        }

        MaskedEmail = user.Email![..1] + "•••" + user.Email[user.Email.LastIndexOf('@')..];

        if (action == null)
        {
            return Page();
        }

        var result = await action(user);

        if (result.Error != null)
        {
            LockedUntil = result.LockedUntil;
            ModelState.AddModelError(result.InvalidCode ? "code" : "", result.Error);

            return Page();
        }

        if (!result.NeedsVerification)
        {
            return RedirectToPage("/Index");
        }

        TempData["AccountStatus"] = "A new code has been sent. Use the latest email.";

        return RedirectToPage("Verify");
    }
}
