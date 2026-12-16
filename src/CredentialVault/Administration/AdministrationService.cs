using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class AdministrationService(
    VaultDb db,
    AdministrationQueries queries,
    VaultAccess access,
    TeamService teams,
    UserManager<AppUser> users,
    AccountService accounts,
    AuditLog audit,
    TimeProvider clock)
{
    public static string? RemovalError(bool self, bool admin, int otherActiveAdmins, bool soleOwner)
    {
        if (self)
        {
            return "You cannot demote, disable or delete your own account.";
        }

        if (admin && otherActiveAdmins < 2)
        {
            return "Keep at least two active admins. Pending invitations do not count.";
        }

        return soleOwner ? TeamService.OwnerRequired : null;
    }

    public async Task<string?> ChangeAsync(
        Guid id,
        string action,
        string? displayName = null,
        string? email = null,
        string? role = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        await db.LockRoleChangesAsync();

        if (!await access.IsAdminAsync())
        {
            return TeamService.Denied;
        }

        var user = await queries.People.SingleOrDefaultAsync(candidate => candidate.Id == id);

        if (user == null)
        {
            return "This account is no longer available.";
        }

        var admin = await queries.AdminIds.ContainsAsync(id);
        var originalName = user.DisplayName;

        var error = await ApplyAsync(
            user,
            admin,
            action,
            displayName: displayName,
            email: email,
            role: role);

        if (error != null)
        {
            // Identity may already have flushed role changes. Discard them before recording failure.
            await transaction.RollbackAsync();
            db.ChangeTracker.Clear();

            audit.Add(
                category: "Admin",
                action: action,
                targetType: "User",
                targetId: id,
                targetName: originalName,
                failure: "Action rejected");

            await db.SaveChangesAsync();

            return error;
        }

        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        return null;
    }

    private async Task<string?> ApplyAsync(
        AppUser user,
        bool admin,
        string action,
        string? displayName,
        string? email,
        string? role)
    {
        var losingAccess = action == "User disabled" || action == "User deleted";

        if (losingAccess || (action == "User edited" && admin && role == "User"))
        {
            var adminIds = queries.AdminIds;
            var otherAdmins = await queries.People.CountAsync(otherUser =>
                otherUser.Id != user.Id
                && otherUser.EmailConfirmed
                && !otherUser.IsDisabled
                && adminIds.Contains(otherUser.Id));

            var activeOwners = teams.ActiveOwners;
            var soleOwner = losingAccess
                && await db.Members.AnyAsync(member => member.UserId == user.Id
                    && member.Role == "Owner"
                    && !activeOwners.Any(owner => owner.VaultId == member.VaultId && owner.UserId != user.Id));

            var error = RemovalError(
                self: access.UserId == user.Id,
                admin: admin,
                otherActiveAdmins: otherAdmins,
                soleOwner: soleOwner);

            if (error != null)
            {
                return error;
            }
        }

        switch (action)
        {
            case "User edited":
                return await EditAsync(
                    user,
                    wasAdmin: admin,
                    displayName: displayName,
                    email: email,
                    role: role);
            case "User disabled" when !user.IsDisabled:
                user.IsDisabled = true;
                user.PendingEmail = null;
                break;
            case "User enabled" when user.IsDisabled:
                user.IsDisabled = false;
                break;
            case "User unlocked":
                user.AccessFailedCount = 0;
                user.LockoutEnd = null;
                break;
            case "User deleted" when user.IsDisabled:
                user.DeletedDate = clock.GetUtcNow().UtcDateTime;

                var personalVault = await db.Vaults.SingleOrDefaultAsync(vault => vault.OwnerUserId == user.Id);
                personalVault?.DeletedDate = user.DeletedDate;

                var memberships = await db.Members.Where(member => member.UserId == user.Id).ToListAsync();

                foreach (var membership in memberships)
                {
                    audit.Add(
                        category: "Change",
                        action: "Member removed",
                        targetType: "User",
                        targetId: user.Id,
                        targetName: user.DisplayName,
                        vaultId: membership.VaultId);
                }

                db.Members.RemoveRange(memberships);
                break;
            case "User deleted":
                return "Disable this account before deleting it.";
            case "Invite resent":
                return Error(await accounts.ResendInviteAsync(user));
            case "Reset link sent":
                return Error(await accounts.ResetAsync(user));
            case "Signed out everywhere":
                return Error(await accounts.RevokeAsync(user));
            default:
                return "This action is unavailable for the account.";
        }

        audit.Add(
            category: "Admin",
            action: action,
            targetType: "User",
            targetId: user.Id,
            targetName: user.DisplayName);

        return Error(losingAccess
            ? await users.UpdateSecurityStampAsync(user)
            : await users.UpdateAsync(user));
    }

    private async Task<string?> EditAsync(
        AppUser user,
        bool wasAdmin,
        string? displayName,
        string? email,
        string? role)
    {
        if (string.IsNullOrWhiteSpace(displayName)
            || displayName.Length > 200
            || string.IsNullOrWhiteSpace(email)
            || (role != "Admin" && role != "User"))
        {
            return "Enter a display name, email and valid role.";
        }

        var changingEmail = !string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase);

        if (changingEmail && user.Id == access.UserId)
        {
            return "Change your own email through Account settings.";
        }

        if (wasAdmin != (role == "Admin"))
        {
            var result = wasAdmin
                ? await users.RemoveFromRoleAsync(user, "Admin")
                : await users.AddToRoleAsync(user, "Admin");

            if (!result.Succeeded)
            {
                return Error(result);
            }

            audit.Add(
                category: "Admin",
                action: "User role changed",
                targetType: "User",
                targetId: user.Id,
                targetName: user.DisplayName,
                fields: ["Role"]);
        }

        var fields = new List<string>();

        if (displayName != user.DisplayName)
        {
            user.DisplayName = displayName;
            fields.Add("DisplayName");

            var result = await users.UpdateAsync(user);

            if (!result.Succeeded)
            {
                return Error(result);
            }
        }

        if (changingEmail)
        {
            var result = await accounts.ChangeEmailAsync(user, email);

            if (!result.Succeeded)
            {
                return Error(result);
            }

            fields.Add("PendingEmail");
        }

        if (fields.Count > 0)
        {
            audit.Add(
                category: "Admin",
                action: "User edited",
                targetType: "User",
                targetId: user.Id,
                targetName: user.DisplayName,
                fields: [.. fields]);
        }

        return null;
    }

    private static string? Error(IdentityResult result)
        => result.Succeeded ? null : result.Errors.FirstOrDefault()?.Description ?? "Unable to update this account.";
}
