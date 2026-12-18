using System.Collections.ObjectModel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Credentials;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EditModel(
    CredentialService credentials,
    CredentialQueries queries,
    CredentialOwnerQueries owners) : PageModel
{
    public IReadOnlyDictionary<string, string> Environments { get; private set; } =
        ReadOnlyDictionary<string, string>.Empty;

    public IReadOnlyList<VaultOption> Vaults { get; private set; } = [];

    [BindProperty(SupportsGet = true)]
    public Guid? Id { get; set; }

    [BindProperty]
    public CredentialInput Input { get; set; } = new();

    [BindProperty, FromForm]
    public string? Snapshot { get; set; }

    private string ConflictKey => $"CredentialConflict-{Id}";

    public bool HasConflict => Id.HasValue && TempData[ConflictKey] is true;

    public string SecretLabel => CredentialInput.SecretLabel(Input.Type);

    // The binder converts an explicitly blank secret to null. Only an omitted field means keep it.
    public bool RequiresSecretEntry => !Id.HasValue || ModelState.ContainsKey("secret");

    public Guid? OriginalVaultId { get; private set; }

    public string? OriginalName { get; private set; }

    public string? Author { get; private set; }

    public DateTime? Created { get; private set; }

    public string? Modifier { get; private set; }

    public DateTime? Modified { get; private set; }

    public DateTime? Rotated { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid? vaultId)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest();
        }

        Vaults = await queries.VaultsAsync(HttpContext.RequestAborted);

        Environments = await queries.EnvironmentsAsync(HttpContext.RequestAborted);

        if (Id.HasValue)
        {
            return await LoadExistingAsync(Id.Value, initial: true) ? Page() : Forbid();
        }

        var vault = Vaults.FirstOrDefault(option => option.Editable && (vaultId == null || option.Id == vaultId));

        if (vault == null)
        {
            return Forbid();
        }

        Input = new CredentialInput
        {
            VaultId = vault.Id,
            Environment = CredentialEnvironment.DefaultName
        };

        return Page();
    }

    public async Task<IActionResult> OnGetOwnersAsync(Guid vaultId, string? term)
    {
        if (!ModelState.IsValid || !Suggestions.CanSearch(term))
        {
            return BadRequest();
        }

        var results = await owners.SearchAsync(vaultId, term, HttpContext.RequestAborted);

        return results == null ? Forbid() : new JsonResult(results);
    }

    public async Task<IActionResult> OnPostAsync([FromForm] string? secret)
    {
        Environments = await queries.EnvironmentsAsync(HttpContext.RequestAborted);

        if (!string.IsNullOrWhiteSpace(Input.Environment) && !Environments.ContainsKey(Input.Environment))
        {
            ModelState.AddModelError("Input.Environment", "Choose an available environment.");
        }

        if (ModelState["Input.Type"]?.Errors.Count > 0)
        {
            ModelState.AddModelError("", "Choose a credential type.");
        }

        if (string.IsNullOrWhiteSpace(secret))
        {
            secret = null;

            if (RequiresSecretEntry)
            {
                ModelState.AddModelError(nameof(secret), $"{SecretLabel} is required.");
            }
        }
        else if (!ModelState.IsValid)
        {
            ModelState.AddModelError(nameof(secret), $"Re-enter the {SecretLabel.ToLowerInvariant()} after correcting the form.");
        }

        if (!ModelState.IsValid)
        {
            // Tag helpers prefer the attempted value. Never redisplay rejected user info.
            var url = Input.UrlForSave();
            var displayUrl = Id.HasValue && url != null ? Input.Url : url;

            if (url != null && url.Contains('@') && !CredentialInput.IsSafeUrl(url))
            {
                displayUrl = "";
            }

            ModelState.SetModelValue("Input.Url", displayUrl, displayUrl);

            Vaults = await queries.VaultsAsync(HttpContext.RequestAborted);

            if (Id.HasValue && !await LoadExistingAsync(Id.Value, initial: false))
            {
                return Forbid();
            }

            return Page();
        }

        var saved = await credentials.SaveAsync(Id, Input, secret, Snapshot);

        if (saved == null)
        {
            return Forbid();
        }

        if (saved.Conflict)
        {
            TempData[ConflictKey] = true;

            return RedirectToPage("/Credentials/Edit", new { id = saved.Id });
        }

        if (saved.Changed)
        {
            TempData["Success"] = Id == null ? "Credential saved." : "Credential updated.";
        }

        return RedirectToPage("/Index", new { id = saved.Id, Input.VaultId });
    }

    private async Task<bool> LoadExistingAsync(Guid id, bool initial)
    {
        var item = await queries.ForEditAsync(id, HttpContext.RequestAborted);

        if (item == null || !Vaults.Any(vault => vault.Id == item.Input.VaultId && vault.Editable))
        {
            return false;
        }

        if (!Environments.ContainsKey(item.Input.Environment))
        {
            throw new InvalidOperationException("The credential's environment is missing from the SQL lookup.");
        }

        // A validation retry must still compare against the version originally displayed.
        if (initial)
        {
            Snapshot = credentials.ProtectEdit(id, item);
        }

        Input = initial ? item.Input : Input with { Type = item.Input.Type };
        OriginalVaultId = item.Input.VaultId;
        OriginalName = item.Input.Name;
        Author = item.Author;
        Created = item.CreatedDate;
        Rotated = item.LastRotatedDate;
        Modified = item.ModifiedDate;
        Modifier = item.Modifier;

        return true;
    }
}
