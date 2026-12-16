using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Admin;

[Authorize(Policy = "Admin")]
public sealed class UserModel(
    AdministrationQueries queries,
    VaultAccess access,
    AdministrationService admin) : PageModel
{
    public AdminUserProfile Profile { get; private set; } = null!;

    public string Methods => string.Join(", ", Profile.Providers.Prepend("Email and password"));

    public bool Self => Profile.Account.Id == access.UserId;

    public bool SavingProfile { get; private set; }

    public bool Unlocking { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid id)
    {
        var profile = await queries.ProfileAsync(id, HttpContext.RequestAborted);

        if (profile == null)
        {
            return NotFound();
        }

        Profile = profile;

        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync(Guid id, string? displayName, string? email, string? role)
    {
        SavingProfile = true;

        var error = await admin.ChangeAsync(
            id,
            "User edited",
            displayName: displayName,
            email: email,
            role: role);

        if (error != null)
        {
            if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 200)
            {
                ModelState.AddModelError(nameof(displayName), "Enter a display name of up to 200 characters.");
            }

            if (!AccountService.ValidEmail(email))
            {
                ModelState.AddModelError(nameof(email), "Enter a valid email address.");
            }
        }

        return await RespondAsync(id, error, "Profile updated.");
    }

    public Task<IActionResult> OnPostDisableAsync(Guid id) => ActAsync(id, "User disabled");

    public Task<IActionResult> OnPostEnableAsync(Guid id) => ActAsync(id, "User enabled");

    public Task<IActionResult> OnPostUnlockAsync(Guid id) => ActAsync(id, "User unlocked");

    public Task<IActionResult> OnPostRevokeAsync(Guid id) => ActAsync(id, "Signed out everywhere");

    public Task<IActionResult> OnPostResendAsync(Guid id) => ActAsync(id, "Invite resent");

    public Task<IActionResult> OnPostResetAsync(Guid id) => ActAsync(id, "Reset link sent");

    public Task<IActionResult> OnPostDeleteAsync(Guid id) => ActAsync(id, "User deleted");

    private async Task<IActionResult> ActAsync(Guid id, string action)
    {
        Unlocking = action == "User unlocked";

        var error = await admin.ChangeAsync(id, action);

        if (action == "User deleted" && error == null)
        {
            TempData["Success"] = "User deleted.";

            return RedirectToPage("/Admin/Index");
        }

        return await RespondAsync(id, error, action + ".");
    }

    private async Task<IActionResult> RespondAsync(Guid id, string? error, string success)
    {
        if (error == TeamService.Denied)
        {
            return Forbid();
        }

        if (error != null)
        {
            if (ModelState.IsValid)
            {
                ModelState.AddModelError("", error);
            }

            return await OnGetAsync(id);
        }

        TempData["Success"] = success;

        return RedirectToPage(new { id });
    }
}
