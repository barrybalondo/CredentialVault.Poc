using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CredentialVault.Pages.Admin;

[Authorize(Policy = "Admin")]
public sealed class CertificatesModel(
    AdministrationQueries queries,
    VaultCertificate certificate,
    ReminderHistory history,
    TimeProvider clock) : PageModel
{
    public AdminTabs Tabs { get; private set; } = null!;

    public VaultCertificate Certificate => certificate;

    public CertificateActivity? Activity { get; } = history.ActivityFor(certificate.Thumbprint);

    public DateTimeOffset Now { get; } = clock.GetUtcNow();

    public async Task OnGetAsync()
    {
        var cancellationToken = HttpContext.RequestAborted;
        Tabs = new AdminTabs(
            TeamCount: await queries.TeamCountAsync(cancellationToken),
            UserCount: await queries.UserCountAsync(cancellationToken));
    }
}
