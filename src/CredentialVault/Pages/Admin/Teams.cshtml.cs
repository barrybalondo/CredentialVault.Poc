using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Admin;

[Authorize(Policy = "Admin")]
public sealed class TeamsModel(AdministrationQueries queries, TeamService teams) : PageModel
{
    public AdminTabs Tabs { get; private set; } = null!;

    public IReadOnlyList<AdminTeamRow> Items { get; private set; } = [];

    public Guid? RenameId { get; private set; }

    public TeamOwnerOption? SelectedOwner { get; private set; }

    public async Task OnGetAsync()
    {
        Items = await queries.TeamsAsync(HttpContext.RequestAborted);

        Tabs = new AdminTabs(
            TeamCount: Items.Count,
            UserCount: await queries.UserCountAsync(HttpContext.RequestAborted));
    }

    public async Task<IActionResult> OnGetOwnersAsync(string? term)
    {
        if (!ModelState.IsValid || !Suggestions.CanSearch(term))
        {
            return BadRequest();
        }

        return new JsonResult(await queries.OwnersAsync(term, HttpContext.RequestAborted));
    }

    // Unknown actions must not render the page without loading its model.
    public IActionResult OnPost() => NotFound();

    public async Task<IActionResult> OnPostCreateAsync(string? name, string? description, Guid? ownerId)
    {
        var error = await teams.ManageAsync(
            "Team created",
            name: name,
            description: description,
            ownerId: ownerId ?? Guid.Empty);

        if (error != null && error != TeamService.Denied)
        {
            ValidateName(name, "teamName");

            if (description?.Length > 500)
            {
                ModelState.AddModelError(nameof(description), "Use up to 500 characters.");
            }

            if (ownerId.HasValue && error != TeamService.InvalidOwner)
            {
                SelectedOwner = await queries.OwnerAsync(ownerId.Value, HttpContext.RequestAborted);
            }

            if (SelectedOwner == null)
            {
                ModelState.AddModelError("firstOwner", TeamService.InvalidOwner);
            }
        }

        return await RespondAsync(error);
    }

    public async Task<IActionResult> OnPostRenameAsync(Guid vaultId, string? name)
    {
        RenameId = vaultId;
        ValidateName(name, $"name-{vaultId}");

        return await RespondAsync(await teams.ManageAsync("Team renamed", vaultId, name));
    }

    private void ValidateName(string? name, string field)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200)
        {
            ModelState.AddModelError(field, "Enter a team name of up to 200 characters.");
        }
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid vaultId)
        => await RespondAsync(await teams.ManageAsync("Team deleted", vaultId));

    private async Task<IActionResult> RespondAsync(string? error)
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

            await OnGetAsync();

            return Page();
        }

        TempData["Success"] = "Teams updated.";

        return RedirectToPage();
    }
}
