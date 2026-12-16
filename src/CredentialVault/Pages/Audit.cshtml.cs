using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages;

public sealed class AuditModel(AuditQueries queries) : PageModel
{
    public static IReadOnlyDictionary<string, string> Categories { get; } = new Dictionary<string, string>()
    {
        [""] = "All events",
        ["SecretAccess"] = "Secret access",
        ["SignIn"] = "Sign-ins",
        ["Change"] = "Changes",
        ["Admin"] = "Admin actions"
    }.AsReadOnly();

    public const int PageSize = AuditPage.Size;

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Category { get; set; }

    [BindProperty(SupportsGet = true)]
    public int Days { get; set; } = 30;

    [BindProperty(SupportsGet = true)]
    public bool? Success { get; set; }

    [BindProperty(SupportsGet = true)]
    public Guid? ActorId { get; set; }

    [BindProperty(SupportsGet = true)]
    public Guid? TargetId { get; set; }

    [BindProperty(SupportsGet = true)]
    public Guid? CredentialId { get; set; }

    public int Number { get; private set; }

    public bool IsAdmin { get; private set; }

    public bool Limited { get; private set; }

    public string? ItemName { get; private set; }

    public IReadOnlyList<AuditEvent> Rows { get; private set; } = [];

    public AuditEvent? Selected { get; private set; }

    public string? ChangedFields { get; private set; }

    public int Total { get; private set; }

    public static string CategoryName(string category) => category switch
    {
        "SignIn" => "Sign-in",
        "Change" => "Change",
        "Admin" => "Admin action",
        "SecretAccess" => "Secret access",
        _ => category
    };

    public string? Link(int number = 1, Guid? id = null, string? category = null, string? handler = null)
    {
        var values = new
        {
            CredentialId,
            TargetId,
            ActorId,
            Search,
            Days,
            Success,
            Category = category ?? Category,
            number,
            id
        };

        return Url.Page("/Audit", handler, values);
    }

    private AuditFilter? ReadFilter()
    {
        if (!ModelState.IsValid || Days is not (1 or 7 or 30 or 90) || !Categories.ContainsKey(Category ?? ""))
        {
            return null;
        }

        return new AuditFilter(
            Days: Days,
            Category: Category,
            ActorId: ActorId,
            TargetId: TargetId,
            CredentialId: CredentialId,
            Success: Success,
            Search: Search);
    }

    public async Task<IActionResult> OnPostExportAsync()
    {
        var filter = ReadFilter();

        if (filter == null)
        {
            return BadRequest();
        }

        var csv = await queries.ExportAsync(filter);

        if (csv == null)
        {
            return Forbid();
        }

        return File(csv, contentType: "text/csv; charset=utf-8", fileDownloadName: "credential-vault-audit.csv");
    }

    public async Task<IActionResult> OnGetAsync(Guid? id, int number = 1)
    {
        var filter = ReadFilter();

        if (filter == null)
        {
            return BadRequest();
        }

        var page = await queries.PageAsync(filter, number);

        if (page == null)
        {
            return Forbid();
        }

        Rows = page.Rows;
        Number = page.Number;
        Total = page.Total;
        Category = page.Category;
        ItemName = page.ItemName;
        IsAdmin = page.IsAdmin;
        Limited = page.Limited;

        if (id.HasValue)
        {
            Selected = Rows.FirstOrDefault(auditEvent => auditEvent.Id == id);

            if (Selected == null)
            {
                return NotFound();
            }

            ChangedFields = ReadChangedFields(Selected.Details);
        }

        return Page();
    }

    private static string? ReadChangedFields(string? details)
    {
        if (details == null)
        {
            return null;
        }

        try
        {
            var changes = JsonSerializer.Deserialize<AuditChangeDetails>(details);

            return changes?.Fields == null ? null : string.Join(", ", changes.Fields);
        }
        catch (JsonException)
        {
            // Keep the event visible even when its optional field list cannot be read.
            return null;
        }
    }
}
