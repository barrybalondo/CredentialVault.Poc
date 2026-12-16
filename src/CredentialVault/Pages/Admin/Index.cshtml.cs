using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Admin;

[Authorize(Policy = "Admin")]
public sealed class IndexModel(
    AdministrationQueries queries,
    AccountService accounts,
    VaultAccess access) : PageModel
{
    public Guid MyId => access.UserId;

    public AdminTabs Tabs { get; private set; } = null!;

    public IReadOnlyList<AdminUserRow> People { get; private set; } = [];

    public string? Query { get; private set; }

    public async Task OnGetAsync(string? query)
    {
        Query = query;

        var cancellationToken = HttpContext.RequestAborted;
        Tabs = new AdminTabs(
            TeamCount: await queries.TeamCountAsync(cancellationToken),
            UserCount: await queries.UserCountAsync(cancellationToken));

        People = await queries.UsersAsync(query, cancellationToken);
    }

    public async Task<IActionResult> OnGetSuggestionsAsync(string? term)
    {
        if (!Suggestions.CanSearch(term))
        {
            return BadRequest();
        }

        return new JsonResult(await queries.SearchAsync(term, HttpContext.RequestAborted));
    }

    public async Task<IActionResult> OnGetDomainsAsync(string? prefix)
    {
        if (prefix is { Length: > 255 } || prefix?.Contains('@') == true)
        {
            return BadRequest();
        }

        return new JsonResult(await queries.DomainsAsync(prefix, HttpContext.RequestAborted));
    }

    public async Task<IActionResult> OnPostInviteAsync(string? email, string? role)
    {
        if (role != "User" && role != "Admin")
        {
            return BadRequest();
        }

        var result = await accounts.InviteAsync(email ?? "", admin: role == "Admin");

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                var field = error.Code == nameof(IdentityErrorDescriber.InvalidEmail) ? nameof(email) : "";
                ModelState.AddModelError(field, error.Description);
            }

            await OnGetAsync(query: null);

            return Page();
        }

        TempData["Success"] = "Invitation sent.";

        return RedirectToPage();
    }
}
