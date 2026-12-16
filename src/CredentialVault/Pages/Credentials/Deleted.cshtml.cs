using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Credentials;

public sealed class DeletedModel(CredentialService credentials, CredentialQueries queries) : PageModel
{
    public IReadOnlyList<DeletedCredentialRow> Items { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Items = await queries.DeletedAsync(HttpContext.RequestAborted);
    }

    public async Task<IActionResult> OnPostRestoreAsync(Guid id)
    {
        if (!await credentials.SetDeletedAsync(id, deleted: false))
        {
            return Forbid();
        }

        TempData["Success"] = "Credential restored with its history.";

        return RedirectToPage();
    }
}
