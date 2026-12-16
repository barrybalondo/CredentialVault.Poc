using System.Text;
using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class AuditQueries(VaultDb db, VaultAccess access, AuditLog audit, TimeProvider clock)
{
    public async Task<(IReadOnlyList<AuditEvent> Activity, AuditEvent? LastSession)> MyActivityAsync()
    {
        var userId = access.UserId;
        var events = db.Events.AsNoTracking()
            .Where(auditEvent => auditEvent.ActorUserId == userId)
            .OrderByDescending(auditEvent => auditEvent.EventDate);

        var activity = (await events.Take(12).ToListAsync()).AsReadOnly();
        var lastSession = activity.FirstOrDefault(auditEvent => auditEvent.EventType == "Signed in")
            ?? await events.FirstOrDefaultAsync(auditEvent => auditEvent.EventType == "Signed in");

        return (activity, lastSession);
    }

    public async Task<AuditPage?> PageAsync(AuditFilter filter, int number)
    {
        var scope = await ScopeAsync(filter);

        if (scope == null)
        {
            return null;
        }

        var events = Filtered(scope, filter);
        var total = await events.CountAsync();

        number = Math.Clamp(number, 1, Math.Max(1, (total + AuditPage.Size - 1) / AuditPage.Size));

        var rows = await events.Skip((number - 1) * AuditPage.Size).Take(AuditPage.Size).ToListAsync();

        return new AuditPage(
            Rows: rows.AsReadOnly(),
            Total: total,
            Number: number,
            IsAdmin: scope.IsAdmin,
            ItemName: scope.ItemName,
            Limited: scope.Limited,
            Category: scope.Category);
    }

    public async Task<byte[]?> ExportAsync(AuditFilter filter)
    {
        var scope = await ScopeAsync(filter);

        if (scope == null || !scope.IsAdmin)
        {
            return null;
        }

        var rows = Filtered(scope, filter)
            .Select(row => new { row.EventDate, row.ActorName, row.EventType, row.TargetName, row.Succeeded });

        var csv = new StringBuilder("When (UTC),Who,What,On,Result\r\n");

        await foreach (var row in rows.AsAsyncEnumerable())
        {
            csv.AppendJoin(
                ',',
                AuditCsv.Cell(row.EventDate.ToString("O")),
                AuditCsv.Cell(row.ActorName),
                AuditCsv.Cell(row.EventType),
                AuditCsv.Cell(row.TargetName),
                AuditCsv.Cell(row.Succeeded ? "Succeeded" : "Failed"));
            csv.Append("\r\n");
        }

        audit.Add("Admin", "Audit log exported");

        await db.SaveChangesAsync();

        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    private async Task<AuditScope?> ScopeAsync(AuditFilter filter)
    {
        var userId = access.UserId;
        var isAdmin = await access.IsAdminAsync();

        var events = db.Events.AsNoTracking();
        string? itemName = null;

        if (filter.CredentialId.HasValue)
        {
            var item = await db.Credentials.Where(credential => credential.Id == filter.CredentialId)
                .Select(credential => new { credential.VaultId, credential.Name, credential.Vault.OwnerUserId })
                .SingleOrDefaultAsync();

            if (item == null)
            {
                return null;
            }

            itemName = item.Name;
            events = events.Where(auditEvent => auditEvent.TargetId == filter.CredentialId
                && auditEvent.TargetType == "Credential");

            if (item.OwnerUserId.HasValue)
            {
                if (item.OwnerUserId != userId)
                {
                    return null;
                }

                var personal = events.Where(auditEvent => auditEvent.Personal && auditEvent.VaultId == item.VaultId);

                return new AuditScope(personal, isAdmin, itemName, Limited: true, Category: filter.Category);
            }

            var role = await access.RoleAsync(item.VaultId);

            if (!isAdmin && role != "Owner" && role != "Editor")
            {
                return null;
            }

            if (!isAdmin && role == "Editor")
            {
                var history = events.Where(auditEvent => !auditEvent.Personal && auditEvent.VaultId == item.VaultId);

                return new AuditScope(history, isAdmin, itemName, Limited: true, Category: "Change");
            }
        }
        else if (!isAdmin && !await access.OwnsTeamAsync())
        {
            return null;
        }

        var owned = db.Members.Where(member => member.UserId == userId
            && member.Role == "Owner"
            && member.Vault.DeletedDate == null);

        var visible = events.Where(auditEvent => !auditEvent.Personal
            && (isAdmin || owned.Any(member => member.VaultId == auditEvent.VaultId)));

        return new AuditScope(visible, isAdmin, itemName, Limited: false, Category: filter.Category);
    }

    private IQueryable<AuditEvent> Filtered(AuditScope scope, AuditFilter filter)
    {
        var from = clock.GetUtcNow().UtcDateTime.AddDays(-filter.Days);
        var events = scope.Events.Where(auditEvent => auditEvent.EventDate >= from);

        if (scope.Category != null)
        {
            events = events.Where(auditEvent => auditEvent.Category == scope.Category);
        }

        if (filter.ActorId.HasValue)
        {
            events = events.Where(auditEvent => auditEvent.ActorUserId == filter.ActorId);
        }

        if (filter.TargetId.HasValue)
        {
            events = events.Where(auditEvent => auditEvent.TargetId == filter.TargetId);
        }

        if (filter.Success.HasValue)
        {
            events = events.Where(auditEvent => auditEvent.Succeeded == filter.Success);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var teams = db.Vaults.Where(vault => !vault.OwnerUserId.HasValue && vault.Name.Contains(filter.Search));
            events = events.Where(auditEvent => auditEvent.ActorName.Contains(filter.Search)
                || auditEvent.ActorEmail.Contains(filter.Search)
                || (auditEvent.TargetName != null && auditEvent.TargetName.Contains(filter.Search))
                || auditEvent.IpAddress.Contains(filter.Search)
                || teams.Any(team => team.Id == auditEvent.VaultId));
        }

        return events
            .OrderByDescending(auditEvent => auditEvent.EventDate)
            .ThenByDescending(auditEvent => auditEvent.Id);
    }
}
