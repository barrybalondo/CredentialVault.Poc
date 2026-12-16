using System.Data;
using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class Maintenance(VaultDb db, AuditLog audit, TimeProvider clock)
{
    public async Task RunAsync(CancellationToken token)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-30);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);

        var vaults = await db.Vaults
            .Where(vault => vault.OwnerUserId != null && vault.DeletedDate <= cutoff)
            .ToListAsync(token);
        var vaultIds = vaults.Select(vault => vault.Id).ToArray();

        var expiredCredentials = db.Credentials.Where(credential => credential.DeletedDate <= cutoff
            || vaultIds.Contains(credential.VaultId));
        var expired = await expiredCredentials
            .Select(credential => new { credential.Id, credential.Name, credential.VaultId, credential.Vault.OwnerUserId })
            .ToListAsync(token);

        foreach (var item in expired)
        {
            audit.Add(
                category: "Change",
                action: "Credential removed for good",
                targetType: "Credential",
                targetId: item.Id,
                targetName: item.Name,
                vaultId: item.VaultId,
                personal: item.OwnerUserId.HasValue);
        }

        await expiredCredentials.ExecuteDeleteAsync(token);

        db.Vaults.RemoveRange(vaults);

        await db.SaveChangesAsync(token);

        await db.Database.ExecuteSqlRawAsync("EXEC dbo.PurgeExpiredAudit", token);

        await transaction.CommitAsync(token);
    }
}
