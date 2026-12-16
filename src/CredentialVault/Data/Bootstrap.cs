using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class Bootstrap(VaultDb db, AccountService accounts)
{
    public async Task InitializeAsync()
    {
        var admins = db.UserRoles
            .Where(userRole => db.Roles.Any(role => role.Id == userRole.RoleId && role.Name == "Admin"));

        // SQL seeds pending admins without an issuance date. Each send commits independently
        // so a refused recipient remains eligible on the next startup.
        var pending = await db.Users.Where(user => user.InvitedDate == null
            && !user.EmailConfirmed
            && !user.IsDisabled
            && user.DeletedDate == null
            && user.PasswordHash == null
            && admins.Any(userRole => userRole.UserId == user.Id)).ToListAsync();

        foreach (var user in pending)
        {
            await accounts.ResendInviteAsync(user);
        }
    }
}
