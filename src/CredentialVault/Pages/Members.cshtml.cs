using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages;

[Authorize]
public sealed class MembersModel(MemberQueries queries, VaultAccess access, TeamService teams) : PageModel
{
    public TeamInfo Team { get; private set; } = null!;

    public Guid MyId => access.UserId;

    public int CredentialCount => Team.CredentialCount;

    public bool IsOwner => Team.IsOwner;

    public IReadOnlyList<TeamMember> People => Team.People;

    public string? FailedAction { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid vaultId)
    {
        var team = await queries.TeamAsync(vaultId, HttpContext.RequestAborted);

        if (team == null)
        {
            return Forbid();
        }

        Team = team;

        return Page();
    }

    public async Task<IActionResult> OnGetCandidatesAsync(Guid vaultId, string? term, bool ownerOnly = false)
    {
        var search = Suggestions.CanSearch(term) ? term : null;
        var candidates = await queries.CandidatesAsync(vaultId, search, ownerOnly, HttpContext.RequestAborted);

        if (candidates == null)
        {
            return Forbid();
        }

        return search == null ? BadRequest() : new JsonResult(candidates);
    }

    public async Task<IActionResult> OnGetOwnerCandidatesAsync(Guid vaultId, string? term)
    {
        var search = Suggestions.CanSearch(term) ? term : null;
        var candidates = await queries.OwnerCandidatesAsync(vaultId, search, HttpContext.RequestAborted);

        if (candidates == null)
        {
            return Forbid();
        }

        return search == null ? BadRequest() : new JsonResult(candidates);
    }

    // Unknown actions must not render the page without loading its model.
    public IActionResult OnPost() => NotFound();

    public async Task<IActionResult> OnPostAddOwnerAsync(Guid vaultId, Guid? ownerId)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest();
        }

        var error = await teams.ManageAsync("Team owner assigned", vaultId, ownerId: ownerId ?? Guid.Empty);

        if (error == TeamService.Denied)
        {
            return Forbid();
        }

        if (error != null)
        {
            ModelState.AddModelError(nameof(ownerId), error);

            return await OnGetAsync(vaultId);
        }

        TempData["Success"] = "Owner added.";

        return RedirectToPage(new { vaultId });
    }

    public async Task<IActionResult> OnPostAddAsync(Guid vaultId, Guid? userId, string? search, string? role)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest();
        }

        return await UpdateAsync(vaultId, "Member added", userId ?? Guid.Empty, role: role, search: search);
    }

    public Task<IActionResult> OnPostChangeAsync(Guid vaultId, Guid userId, string? role, string? currentRole)
        => UpdateAsync(vaultId, "Member role changed", userId, role: role, currentRole: currentRole);

    public Task<IActionResult> OnPostRemoveAsync(Guid vaultId, Guid userId)
        => UpdateAsync(vaultId, "Member removed", userId);

    public Task<IActionResult> OnPostLeaveAsync(Guid vaultId)
        => UpdateAsync(vaultId, "Member left", access.UserId);

    private async Task<IActionResult> UpdateAsync(
        Guid vaultId,
        string action,
        Guid userId,
        string? role = null,
        string? search = null,
        string? currentRole = null)
    {
        var error = await teams.ChangeMemberAsync(
            vaultId, action, userId, role: role, search: search, currentRole: currentRole);

        if (error == TeamService.Denied)
        {
            return Forbid();
        }

        if (error != null)
        {
            FailedAction = action;

            if (action == "Member added" && string.IsNullOrWhiteSpace(search))
            {
                ModelState.AddModelError(nameof(search), "Enter a name or email.");
            }
            else if (action == "Member added" && error == TeamService.InvalidOwner)
            {
                ModelState.AddModelError(nameof(role), error);
            }
            else
            {
                ModelState.AddModelError("", error);
            }

            return await OnGetAsync(vaultId);
        }

        TempData["Success"] = action == "Member left" ? "You left the team." : action + ".";

        if (MyId == userId && (action == "Member left" || action == "Member removed"))
        {
            return RedirectToPage("/Index");
        }

        return RedirectToPage(new { vaultId });
    }
}
