using System.Data;
using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class TeamService(
    VaultDb db,
    VaultAccess access,
    AuditLog audit,
    TimeProvider clock)
{
    public const string Denied = "You do not have permission to perform this action.";

    public const string OwnerRequired = "Assign another active Owner first. Every team needs at least one.";

    internal const string InvalidOwner = "Choose a confirmed, enabled account as Owner.";

    internal IQueryable<Vault> Teams => db.Vaults.Where(vault => vault.OwnerUserId == null && vault.DeletedDate == null);

    internal IQueryable<AppUser> Candidates => db.Users.AsNoTracking()
        .Where(user => user.DeletedDate == null && !user.IsDisabled);

    internal IQueryable<AppUser> OwnerCandidates => Candidates.Where(user => user.EmailConfirmed);

    internal IQueryable<VaultMember> ActiveOwners => db.Members.Where(member =>
        member.Role == "Owner"
        && member.User.EmailConfirmed
        && !member.User.IsDisabled
        && member.User.DeletedDate == null);

    public async Task<string?> ManageAsync(
        string action,
        Guid vaultId = default,
        string? name = null,
        string? description = null,
        Guid ownerId = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        await db.LockRoleChangesAsync();

        var team = action == "Team created"
            ? new Vault
            {
                Description = description,
                CreatedDate = clock.GetUtcNow().UtcDateTime,
                CreatedByUserId = access.UserId
            }
            : await Teams.SingleOrDefaultAsync(vault => vault.Id == vaultId);

        var error = team == null || !await access.IsAdminAsync()
            ? Denied
            : await ApplyTeamChangeAsync(
                team,
                action,
                name: name?.Trim(),
                description: description,
                ownerId: ownerId);

        if (error != null)
        {
            db.ChangeTracker.Clear();
        }

        if (error != null || action != "Team owner assigned")
        {
            audit.Add(
                category: "Admin",
                action: action,
                targetType: "Team",
                targetId: team?.Id,
                targetName: team?.Name,
                vaultId: team?.Id,
                failure: error);
        }

        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        return error;
    }

    private async Task<string?> ApplyTeamChangeAsync(
        Vault team,
        string action,
        string? name,
        string? description,
        Guid ownerId)
    {
        if (action == "Team deleted")
        {
            if (await db.Credentials.AnyAsync(credential => credential.VaultId == team.Id))
            {
                return "Move all credentials first. Items in Recently deleted also prevent team deletion.";
            }

            var members = await db.Members.Where(member => member.VaultId == team.Id).ToListAsync();

            db.Members.RemoveRange(members);
            db.Vaults.Remove(team);

            return null;
        }

        if (action == "Team created" || action == "Team renamed")
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 200 || description?.Length > 500)
            {
                return "Enter a team name up to 200 characters and a description up to 500 characters.";
            }

            team.Name = name;

            if (action == "Team renamed")
            {
                return null;
            }

            db.Vaults.Add(team);
        }
        else if (action != "Team owner assigned" || await access.RoleAsync(team.Id) == "Owner")
        {
            return Denied;
        }

        var user = await OwnerCandidates.SingleOrDefaultAsync(candidate => candidate.Id == ownerId);

        if (user == null)
        {
            return InvalidOwner;
        }

        var member = await db.Members.FindAsync(team.Id, ownerId);

        if (member == null)
        {
            AddMember(team.Id, user.Id, "Owner");
        }
        else if (member.Role == "Owner")
        {
            return InvalidOwner;
        }
        else
        {
            member.Role = "Owner";
        }

        audit.Add(
            category: "Admin",
            action: "Team owner assigned",
            targetType: "User",
            targetId: user.Id,
            targetName: user.DisplayName,
            vaultId: team.Id);

        return null;
    }

    public async Task<string?> ChangeMemberAsync(
        Guid vaultId,
        string action,
        Guid userId,
        string? role = null,
        string? search = null,
        string? currentRole = null)
    {
        // Hold the membership and owner-count checks through commit, including concurrent departures.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        await db.LockRoleChangesAsync();

        var team = await Teams.SingleOrDefaultAsync(vault => vault.Id == vaultId);

        var myRole = team == null ? null : await access.RoleAsync(vaultId);

        var leave = myRole != null && action == "Member left" && userId == access.UserId;
        var adminDemotion = team != null && myRole != "Owner"
            && action == "Member role changed" && role == "Viewer"
            && await access.IsAdminAsync()
            && await db.Members.AnyAsync(member => member.VaultId == vaultId
                && member.UserId == userId && member.Role == "Owner");

        string? error = null;
        AppUser? target = null;

        if (myRole != "Owner" && !leave && !adminDemotion)
        {
            error = Denied;
        }
        else if (action == "Member added" && userId != Guid.Empty)
        {
            target = await Candidates.SingleOrDefaultAsync(user => user.Id == userId && user.Email == search);
        }
        else if (action == "Member added")
        {
            var match = search?.Trim();

            var users = await Candidates
                .Where(user => user.Email == match || user.DisplayName == match)
                .Take(2)
                .ToListAsync();

            if (string.IsNullOrWhiteSpace(match) || users.Count != 1)
            {
                error = "Choose an existing account by unique name or email.";
            }
            else
            {
                target = users.Single();
            }
        }
        else
        {
            target = await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == userId);
        }

        error ??= target == null
            ? "Account unavailable."
            : await ApplyMembershipAsync(vaultId, target, action, role: role, currentRole: currentRole);

        audit.Add(
            category: "Change",
            action: action,
            targetType: "User",
            targetId: target?.Id,
            targetName: target?.DisplayName,
            vaultId: team?.Id,
            failure: error);

        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        return error;
    }

    private async Task<string?> ApplyMembershipAsync(
        Guid vaultId,
        AppUser target,
        string action,
        string? role,
        string? currentRole)
    {
        var member = await db.Members.FindAsync(vaultId, target.Id);

        if (action == "Member added" || action == "Member role changed")
        {
            if (role != "Owner" && role != "Editor" && role != "Viewer")
            {
                return "Choose Owner, Editor or Viewer.";
            }

            if (target.IsDisabled || target.DeletedDate != null)
            {
                return "The account is unavailable.";
            }

            if (role == "Owner" && !target.EmailConfirmed)
            {
                return InvalidOwner;
            }
        }

        if (action == "Member added")
        {
            if (member != null)
            {
                return "This account is already a member.";
            }

            AddMember(vaultId, target.Id, role!);

            return null;
        }

        if (member == null)
        {
            return "This user no longer belongs to the team.";
        }

        // A stale Viewer or Editor row must not silently demote a newly promoted Owner.
        if (currentRole != null && member.Role != currentRole)
        {
            return "This member’s role changed. Check the updated role and try again.";
        }

        if (member.Role == "Owner"
            && (role != "Owner" || action != "Member role changed")
            && !await ActiveOwners.AnyAsync(owner => owner.VaultId == vaultId && owner.UserId != target.Id))
        {
            return OwnerRequired;
        }

        if (action == "Member role changed")
        {
            member.Role = role!;

            return null;
        }

        if (action == "Member removed" || (action == "Member left" && target.Id == access.UserId))
        {
            db.Members.Remove(member);

            return null;
        }

        return Denied;
    }

    private void AddMember(Guid vaultId, Guid userId, string role)
    {
        db.Members.Add(new VaultMember
        {
            VaultId = vaultId,
            UserId = userId,
            Role = role,
            AddedDate = clock.GetUtcNow().UtcDateTime,
            AddedByUserId = access.UserId
        });
    }
}
