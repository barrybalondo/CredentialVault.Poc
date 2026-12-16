using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class VaultAccess(VaultDb db, IHttpContextAccessor httpContextAccessor)
{
    public Guid UserId => Guid.Parse(httpContextAccessor.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    internal IQueryable<Vault> Visible()
    {
        var id = UserId;

        return db.Vaults.Where(vault => vault.DeletedDate == null
            && (vault.OwnerUserId == id
                || (vault.OwnerUserId == null && vault.Members.Any(member => member.UserId == id))));
    }

    internal IQueryable<Credential> VisibleCredentials()
    {
        var allowed = Visible().Select(vault => vault.Id);

        return db.Credentials.AsNoTracking().Where(credential => allowed.Contains(credential.VaultId));
    }

    internal IQueryable<Vault> Editable()
    {
        var id = UserId;

        return Visible().Where(vault => vault.OwnerUserId == id
            || vault.Members.Any(member => member.UserId == id
                && (member.Role == "Editor" || member.Role == "Owner")));
    }

    public Task<string?> RoleAsync(Guid vaultId)
    {
        var id = UserId;

        return Visible().Where(vault => vault.Id == vaultId)
            .Select(vault => vault.OwnerUserId == id
                ? "Owner"
                : vault.Members.Where(member => member.UserId == id).Select(member => member.Role).FirstOrDefault())
            .SingleOrDefaultAsync();
    }

    public Task<bool> IsAdminAsync() => db.AdminIds.ContainsAsync(UserId);

    public Task<bool> OwnsTeamAsync()
    {
        var id = UserId;

        return db.Members.AnyAsync(member => member.UserId == id
            && member.Role == "Owner"
            && member.Vault.DeletedDate == null);
    }
}
