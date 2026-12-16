using System.Collections.ObjectModel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(
    CredentialService credentials,
    CredentialQueries queries,
    VaultAccess access) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public Guid? VaultId { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Type { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Environment { get; set; }

    public IReadOnlyDictionary<string, string> Environments { get; private set; } =
        ReadOnlyDictionary<string, string>.Empty;

    public int Number { get; private set; }

    public int Total { get; private set; }

    public bool HasMore => Number * CredentialQueries.PageSize < Total;

    public int Showing => (Number - 1) * CredentialQueries.PageSize + Items.Count;

    public IReadOnlyList<VaultOption> Vaults { get; private set; } = [];

    public VaultOption? Current => Vaults.FirstOrDefault(vault => vault.Id == VaultId);

    public IReadOnlyList<CredentialRow> Items { get; private set; } = [];

    public CredentialDetail? Selected { get; private set; }

    public bool CanEdit { get; private set; }

    public bool ShowHistory { get; private set; }

    private CredentialFilter Filter => new(VaultId, Search, Type, Environment);

    public string? Link(int number, Guid? id = null)
    {
        return Url.Page("/Index", new { number, id, VaultId, Search, Type, Environment });
    }

    public string? Expiry(DateOnly? date)
    {
        return ExpiryLabel(date, queries.Today);
    }

    public static string? ExpiryLabel(DateOnly? date, DateOnly today)
    {
        var days = date?.DayNumber - today.DayNumber;

        return days switch
        {
            < 0 => "Expired",
            0 => "Expires today",
            1 => "Expires tomorrow",
            <= 30 => $"Expires in {days} days",
            _ => null
        };
    }

    public async Task<IActionResult> OnGetSuggestionsAsync()
    {
        if (!ModelState.IsValid || !Suggestions.CanSearch(Search))
        {
            return BadRequest();
        }

        var results = await queries.SuggestionsAsync(Filter, HttpContext.RequestAborted);

        return results == null ? Forbid() : new JsonResult(results);
    }

    public async Task<IActionResult> OnGetAsync(Guid? id, int number = 1)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest();
        }

        Vaults = await queries.VaultsAsync(HttpContext.RequestAborted);

        if (VaultId.HasValue && Current == null)
        {
            return Forbid();
        }

        Environments = await queries.EnvironmentsAsync(HttpContext.RequestAborted);

        if (Environment != null && !Environments.ContainsKey(Environment))
        {
            return BadRequest();
        }

        var result = await queries.ListAsync(
            filter: Filter,
            id: id,
            requestedPage: Request.Query.ContainsKey("number") ? number : null,
            cancellationToken: HttpContext.RequestAborted);

        if (result == null)
        {
            return NotFound();
        }

        Total = result.Total;
        Number = result.Number;
        Items = result.Items;
        Selected = result.Selected;

        if (Selected == null)
        {
            return Page();
        }

        CanEdit = Vaults.Any(vault => vault.Id == Selected.VaultId && vault.Editable);

        ShowHistory = CanEdit || await access.IsAdminAsync();

        return Page();
    }

    public async Task<IActionResult> OnPostSecretAsync(Guid id, string operation)
    {
        var value = await credentials.FetchAsync(id, operation);

        if (value == null)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        return new JsonResult(new { value });
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        if (!await credentials.SetDeletedAsync(id, deleted: true))
        {
            return Forbid();
        }

        TempData["Success"] = "Credential moved to Recently deleted.";

        return RedirectToPage("/Index", new { VaultId });
    }
}
