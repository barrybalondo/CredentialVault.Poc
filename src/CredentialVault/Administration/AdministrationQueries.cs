using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class AdministrationQueries(VaultDb db, TeamService teams, TimeProvider clock)
{
    internal IQueryable<AppUser> People => db.Users.Where(user => user.DeletedDate == null);

    internal IQueryable<Guid> AdminIds => db.AdminIds;

    internal static string Status(bool disabled, bool confirmed, DateTimeOffset? lockoutEnd, DateTimeOffset now)
    {
        if (disabled)
        {
            return "Disabled";
        }

        if (!confirmed)
        {
            return "Pending";
        }

        return lockoutEnd > now ? "Locked out" : "Active";
    }

    internal static IQueryable<AuditEvent> TeamSecretAccesses(IQueryable<AuditEvent> events, Guid id, DateTime now)
    {
        var since = now.AddDays(-90);

        return events.Where(auditEvent => auditEvent.ActorUserId == id
            && !auditEvent.Personal
            && auditEvent.VaultId != null
            && auditEvent.TargetType == "Credential"
            && auditEvent.TargetId != null
            && auditEvent.Category == "SecretAccess"
            && auditEvent.Succeeded
            && auditEvent.EventDate >= since
            && auditEvent.EventDate <= now);
    }

    internal async Task<IReadOnlyList<CertificateRecipient>> CertificateRecipientsAsync(CancellationToken cancellationToken)
    {
        var admins = AdminIds;

        var recipients = await People
            .Where(user => !user.IsDisabled && user.EmailConfirmed && user.Email != null && admins.Contains(user.Id))
            .Select(user => new CertificateRecipient(user.Id, user.DisplayName, user.Email!))
            .ToListAsync(cancellationToken);

        return recipients.AsReadOnly();
    }

    public Task<int> UserCountAsync(CancellationToken cancellationToken)
        => People.CountAsync(cancellationToken);

    public Task<int> TeamCountAsync(CancellationToken cancellationToken)
        => teams.Teams.CountAsync(cancellationToken);

    public async Task<IReadOnlyList<AdminUserRow>> UsersAsync(string? query, CancellationToken cancellationToken)
    {
        var rows = await UserRows(query).ToListAsync(cancellationToken);

        return rows.AsReadOnly();
    }

    internal IQueryable<AdminUserRow> UserRows(string? query)
    {
        var people = People;

        if (!string.IsNullOrWhiteSpace(query))
        {
            people = people.Where(user => user.DisplayName.Contains(query)
                || user.Email!.Contains(query)
                || db.Members.Any(member => member.UserId == user.Id && member.Vault.Name.Contains(query)));
        }

        var admins = AdminIds;
        var now = clock.GetUtcNow();

        return people.OrderBy(user => user.DisplayName).ThenBy(user => user.Email)
            .Select(user => new AdminUserRow(
                user.Id,
                user.DisplayName,
                user.Email!,
                admins.Contains(user.Id) ? "Admin" : "User",
                Status(
                    disabled: user.IsDisabled,
                    confirmed: user.EmailConfirmed,
                    lockoutEnd: user.LockoutEnd,
                    now: now),
                user.LastSignIn,
                db.Members.Where(member => member.UserId == user.Id).OrderBy(member => member.Vault.Name)
                    .Select(member => member.Vault.Name).ToList()));
    }

    public async Task<IReadOnlyList<Suggestion>> SearchAsync(string term, CancellationToken cancellationToken)
    {
        var people = await Suggestions.MatchingPeople(People, term)
            .Select(user => new Suggestion(user.Email!, user.DisplayName, user.Email, "User"))
            .ToListAsync(cancellationToken);

        var matchingTeams = await teams.Teams
            .Where(team => team.Name.Contains(term))
            .Select(team => team.Name)
            .Distinct()
            .OrderBy(name => name)
            .Take(Suggestions.Limit)
            .Select(name => new Suggestion(name, name, null, "Team"))
            .ToListAsync(cancellationToken);

        // Leave room for both categories when many people share the same prefix.
        var personCount = Math.Max(Suggestions.Limit / 2, Suggestions.Limit - matchingTeams.Count);

        return [.. people.Take(personCount).Concat(matchingTeams).Take(Suggestions.Limit)];
    }

    public async Task<IReadOnlyList<string>> DomainsAsync(string? prefix, CancellationToken cancellationToken)
    {
        var fragment = prefix?.ToLowerInvariant() ?? "";

        return await People
            .Where(user => !user.IsDisabled && user.EmailConfirmed && user.Email != null && user.Email.Contains('@'))
            .Select(user => user.Email!.Substring(user.Email.IndexOf('@') + 1).ToLower())
            .Where(domain => domain != "" && domain.StartsWith(fragment))
            .Distinct()
            .OrderBy(domain => domain)
            .Take(Suggestions.Limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AdminTeamRow>> TeamsAsync(CancellationToken cancellationToken)
    {
        var rows = await TeamRows().ToListAsync(cancellationToken);

        return rows.AsReadOnly();
    }

    internal IQueryable<AdminTeamRow> TeamRows()
    {
        var owners = teams.ActiveOwners;

        return teams.Teams.OrderBy(team => team.Name).Select(team => new AdminTeamRow(
            team.Id,
            team.Name,
            team.Description,
            team.Members.Count,
            db.Credentials.Count(credential => credential.VaultId == team.Id),
            owners.Any(member => member.VaultId == team.Id),
            team.Members.Where(member => member.Role == "Owner").OrderBy(member => member.User.DisplayName)
                .Select(member => member.User.DisplayName)
                .ToList()));
    }

    public Task<TeamOwnerOption?> OwnerAsync(Guid id, CancellationToken cancellationToken)
        => teams.OwnerCandidates.Where(user => user.Id == id)
            .Select(user => new TeamOwnerOption(user.Id, user.DisplayName, user.Email!))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Suggestion>> OwnersAsync(string term, CancellationToken cancellationToken)
        => await Suggestions.PeopleAsync(teams.OwnerCandidates, term, cancellationToken);

    internal IQueryable<AdminUserDetails> UserDetails(Guid id)
    {
        return People.Where(user => user.Id == id)
            .Select(user => new AdminUserDetails(
                user.Id,
                user.DisplayName,
                user.Email!,
                user.PendingEmail,
                user.EmailConfirmed,
                user.IsDisabled,
                user.LockoutEnd,
                user.PasswordChanged,
                user.LastSignIn));
    }

    public async Task<AdminUserProfile?> ProfileAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await UserDetails(id).SingleOrDefaultAsync(cancellationToken);

        if (user == null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var status = Status(
            disabled: user.IsDisabled,
            confirmed: user.EmailConfirmed,
            lockoutEnd: user.LockoutEnd,
            now: now);

        var role = await AdminIds.ContainsAsync(id, cancellationToken) ? "Admin" : "User";

        var providers = await db.UserLogins.Where(login => login.UserId == id)
            .Select(login => login.ProviderDisplayName ?? login.LoginProvider)
            .ToListAsync(cancellationToken);

        var personalCount = await db.Credentials.CountAsync(
            credential => credential.Vault.OwnerUserId == id && credential.DeletedDate == null,
            cancellationToken);

        var memberships = await db.Members.Where(member => member.UserId == id).OrderBy(member => member.Vault.Name)
            .Select(member => new UserTeamMembership(
                member.Vault.Name,
                member.Role,
                member.AddedDate,
                db.Users.Where(addedBy => addedBy.Id == member.AddedByUserId)
                    .Select(addedBy => addedBy.DisplayName)
                    .FirstOrDefault()))
            .ToListAsync(cancellationToken);

        var activity = await db.Events
            .Where(auditEvent => !auditEvent.Personal
                && (auditEvent.ActorUserId == id || (auditEvent.TargetType == "User" && auditEvent.TargetId == id)))
            .OrderByDescending(auditEvent => auditEvent.EventDate)
            .Take(6)
            .Select(auditEvent => new AdminUserActivity(
                auditEvent.EventDate,
                auditEvent.EventType,
                auditEvent.TargetName,
                auditEvent.Succeeded))
            .ToListAsync(cancellationToken);

        var distinctSecrets = await TeamSecretAccesses(db.Events, id, now.UtcDateTime)
            .Select(auditEvent => auditEvent.TargetId).Distinct().CountAsync(cancellationToken);

        return new AdminUserProfile(
            Account: user,
            Role: role,
            Status: status,
            Providers: providers.AsReadOnly(),
            Teams: memberships.AsReadOnly(),
            PersonalCount: personalCount,
            DistinctSecrets: distinctSecrets,
            Activity: activity.AsReadOnly());
    }
}
