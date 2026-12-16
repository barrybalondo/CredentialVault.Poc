using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class MemberQueries(VaultDb db, VaultAccess access, TeamService teams)
{
    // Only an Admin can see another account's application role.
    private IQueryable<Guid> VisibleAdminIds()
    {
        var userId = access.UserId;
        var admins = db.AdminIds;

        return admins.Where(_ => admins.Contains(userId));
    }

    public async Task<TeamInfo?> TeamAsync(Guid vaultId, CancellationToken cancellationToken)
    {
        var userId = access.UserId;
        var isAdmin = await access.IsAdminAsync();
        var team = await teams.Teams
            .Where(vault => vault.Id == vaultId && (isAdmin || vault.Members.Any(member => member.UserId == userId)))
            .Select(vault => new
            {
                vault.Name,
                Role = vault.Members.Where(member => member.UserId == userId)
                    .Select(member => member.Role).SingleOrDefault(),
                CredentialCount = db.Credentials.Count(credential =>
                    credential.VaultId == vault.Id && credential.DeletedDate == null)
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (team == null)
        {
            return null;
        }

        var isOwner = team.Role == "Owner";
        var adminView = isAdmin && !isOwner;
        var people = isOwner || adminView ? await RosterAsync(vaultId, adminView, cancellationToken) : [];

        return new TeamInfo(
            vaultId,
            team.Name,
            team.CredentialCount,
            IsOwner: isOwner,
            IsMember: team.Role != null,
            IsAdminView: adminView,
            People: people);
    }

    private async Task<IReadOnlyList<TeamMember>> RosterAsync(
        Guid vaultId,
        bool ownersOnly,
        CancellationToken cancellationToken)
    {
        var admins = VisibleAdminIds();
        var people = await db.Members
            .Where(member => member.VaultId == vaultId && (!ownersOnly || member.Role == "Owner"))
            .OrderBy(member => member.User.DisplayName)
            .Select(member => new TeamMember(
                member.UserId,
                member.User.DisplayName,
                member.User.Email!,
                member.Role,
                Pending: !member.User.EmailConfirmed,
                Disabled: member.User.IsDisabled,
                ShowAdminReminder: admins.Contains(member.UserId),
                LastAccess: ownersOnly ? null : db.Events.Where(auditEvent => auditEvent.ActorUserId == member.UserId
                    && auditEvent.VaultId == vaultId
                    && auditEvent.Succeeded
                    && !auditEvent.Personal
                    && auditEvent.Category == "SecretAccess")
                    .Max(auditEvent => (DateTime?)auditEvent.EventDate)))
            .ToListAsync(cancellationToken);

        return people.AsReadOnly();
    }

    public async Task<IReadOnlyList<Suggestion>?> CandidatesAsync(
        Guid vaultId,
        string? term,
        bool ownerOnly,
        CancellationToken cancellationToken)
    {
        var userId = access.UserId;

        if (!await teams.ActiveOwners.AnyAsync(member => member.VaultId == vaultId
            && member.UserId == userId && member.Vault.OwnerUserId == null
            && member.Vault.DeletedDate == null, cancellationToken))
        {
            return null;
        }

        // Reject unauthorized callers before reporting an invalid search.
        if (term == null)
        {
            return [];
        }

        var eligible = ownerOnly ? teams.OwnerCandidates : teams.Candidates;
        var candidates = eligible.Where(user =>
            !db.Members.Any(member => member.VaultId == vaultId && member.UserId == user.Id));

        return await Suggestions.PeopleAsync(candidates, term, cancellationToken, VisibleAdminIds());
    }

    public async Task<IReadOnlyList<Suggestion>?> OwnerCandidatesAsync(
        Guid vaultId,
        string? term,
        CancellationToken cancellationToken)
    {
        if (!await access.IsAdminAsync() || !await teams.Teams.AnyAsync(vault => vault.Id == vaultId, cancellationToken)
            || await access.RoleAsync(vaultId) == "Owner")
        {
            return null;
        }

        if (term == null)
        {
            return [];
        }

        var candidates = teams.OwnerCandidates.Where(user => !db.Members.Any(member =>
            member.VaultId == vaultId && member.UserId == user.Id && member.Role == "Owner"));

        return await Suggestions.PeopleAsync(candidates, term, cancellationToken, VisibleAdminIds());
    }
}
