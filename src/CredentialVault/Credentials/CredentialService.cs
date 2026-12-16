using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class CredentialService(
    VaultDb db,
    VaultAccess access,
    AuditLog audit,
    IDataProtectionProvider provider,
    TimeProvider clock)
{
    private readonly IDataProtector protector = provider.CreateProtector("CredentialVault.Secrets.v1");

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<Guid?> SaveAsync(Guid? id, CredentialInput input, string? secret)
    {
        // Hold the source and destination permission checks through the write.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var action = id == null ? "Credential created" : "Credential edited";
        var destination = await access.Editable().AsTracking()
            .SingleOrDefaultAsync(vault => vault.Id == input.VaultId);

        if (destination == null)
        {
            await DenyAsync(action, id);

            await transaction.CommitAsync();

            return null;
        }

        Credential item;

        if (id.HasValue)
        {
            var existing = await EditableItemAsync(id.Value);

            if (existing == null || existing.Type != input.Type || existing.DeletedDate != null)
            {
                await DenyAsync(action, id);

                await transaction.CommitAsync();

                return null;
            }

            item = existing;

            if (existing.VaultId != destination.Id)
            {
                action = "Credential moved";

                // Both vaults retain their own event. Never expose names from the other scope.
                Record(existing, action);
            }
        }
        else
        {
            item = new Credential
            {
                Type = input.Type,
                CreatedByUserId = access.UserId,
                CreatedDate = Now
            };

            db.Credentials.Add(item);
        }

        input.ApplyTo(item);
        item.Vault = destination;

        if (secret != null)
        {
            item.SecretEncrypted = protector.Protect(secret);
            item.LastRotatedDate = Now;
        }

        string[]? fields = null;

        if (id.HasValue)
        {
            fields = [.. db.Entry(item).Properties
                .Where(property => property.IsModified
                    && property.Metadata.Name != nameof(Credential.LastRotatedDate))
                .Select(property => property.Metadata.Name == nameof(Credential.SecretEncrypted)
                    ? "Secret"
                    : property.Metadata.Name)];

            item.ModifiedDate = Now;
            item.ModifiedByUserId = access.UserId;
        }

        Record(item, action, fields);

        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        return item.Id;
    }

    public async Task<bool> SetDeletedAsync(Guid id, bool deleted)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var item = await EditableItemAsync(id);
        var action = deleted ? "Credential deleted" : "Credential restored";
        var now = Now;

        if (item == null || item.DeletedDate.HasValue == deleted || item.DeletedDate <= now.AddDays(-30))
        {
            await DenyAsync(action, id);

            await transaction.CommitAsync();

            return false;
        }

        item.DeletedDate = deleted ? now : null;
        item.DeletedByUserId = deleted ? access.UserId : null;

        Record(item, action);

        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        return true;
    }

    public async Task<string?> FetchAsync(Guid id, string operation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var item = await access.VisibleCredentials().Include(credential => credential.Vault)
            .SingleOrDefaultAsync(credential => credential.Id == id && credential.DeletedDate == null);

        var (action, value, failure) = ReadSecret(item, operation);

        audit.Add(
            category: "SecretAccess",
            action: action,
            targetType: "Credential",
            targetId: item?.Id,
            targetName: item?.Name,
            vaultId: item?.VaultId,
            personal: item?.Vault.OwnerUserId != null,
            failure: failure);

        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        return value;
    }

    private (string Action, string? Value, string? Failure) ReadSecret(Credential? item, string operation)
    {
        var action = operation switch
        {
            "reveal" => "Revealed secret",
            "copy" => "Copied secret",
            "connection" => "Copied connection string",
            "azure" => "Copied AzureAd JSON",
            _ => null
        };

        if (item == null
            || action == null
            || (operation == "connection" && item.Type != "Database")
            || (operation == "azure" && item.Type != "OAuthClient"))
        {
            return (action ?? "Secret request", null, "Access denied");
        }

        try
        {
            var secret = protector.Unprotect(item.SecretEncrypted);

            return (action, FormatSecret(item, operation, secret), null);
        }
        catch (CryptographicException)
        {
            return (action, null, "Unable to decrypt");
        }
        catch (ArgumentException)
        {
            return (action, null, "Invalid connection details");
        }
    }

    public static string FormatSecret(Credential item, string operation, string secret)
    {
        if (operation == "connection")
        {
            return new SqlConnectionStringBuilder
            {
                DataSource = item.Host ?? "",
                InitialCatalog = item.DatabaseName ?? "",
                UserID = item.Username ?? "",
                Password = secret
            }.ConnectionString;
        }

        if (operation == "azure")
        {
            return JsonSerializer.Serialize(new
            {
                AzureAd = new { item.TenantId, ClientId = item.Username, ClientSecret = secret }
            });
        }

        return secret;
    }

    private Task<Credential?> EditableItemAsync(Guid id)
    {
        var editable = access.Editable().Select(vault => vault.Id);

        return db.Credentials.Include(credential => credential.Vault)
            .SingleOrDefaultAsync(credential => credential.Id == id && editable.Contains(credential.VaultId));
    }

    private async Task DenyAsync(string action, Guid? id)
    {
        var credentialInfo = await access.VisibleCredentials().Where(credential => credential.Id == id)
            .Select(credential => new { credential.Id, credential.Name, credential.VaultId, credential.Vault.OwnerUserId })
            .SingleOrDefaultAsync();

        audit.Add(
            category: "Change",
            action: action,
            targetType: "Credential",
            targetId: credentialInfo?.Id,
            targetName: credentialInfo?.Name,
            vaultId: credentialInfo?.VaultId,
            personal: credentialInfo?.OwnerUserId != null,
            failure: "Change denied");

        await db.SaveChangesAsync();
    }

    private void Record(Credential item, string action, string[]? fields = null)
    {
        audit.Add(
            category: "Change",
            action: action,
            targetType: "Credential",
            targetId: item.Id,
            targetName: item.Name,
            vaultId: item.VaultId,
            personal: item.Vault.OwnerUserId != null,
            fields: fields);
    }
}
