using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class CredentialOwnerQueries(VaultDb db, VaultAccess access)
{
    public async Task<IReadOnlyList<Suggestion>?> SearchAsync(
        Guid vaultId,
        string term,
        CancellationToken cancellationToken)
    {
        var userId = access.UserId;
        var vault = await access.Editable()
            .Where(vault => vault.Id == vaultId)
            .Select(vault => new
            {
                CanSeeMembers = vault.OwnerUserId == null
                    && vault.Members.Any(member => member.UserId == userId && member.Role == "Owner")
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (vault == null)
        {
            return null;
        }

        var candidates = db.Users.Where(user => user.EmailConfirmed && !user.IsDisabled && user.DeletedDate == null
            && user.DisplayName.Length <= 200
            && (user.Id == userId || (vault.CanSeeMembers
                && db.Members.Any(member => member.VaultId == vaultId && member.UserId == user.Id))));

        var people = await Suggestions.MatchingPeople(candidates, term)
            .Select(user => new Suggestion(user.DisplayName, user.DisplayName, user.Email, "Person"))
            .ToListAsync(cancellationToken);

        var teams = await access.Visible()
            .Where(team => team.OwnerUserId == null && team.Name.Contains(term))
            .Select(team => team.Name)
            .Distinct()
            .OrderBy(name => name)
            .Take(Suggestions.Limit)
            .Select(name => new Suggestion(name, name, null, "Team"))
            .ToListAsync(cancellationToken);

        var previous = await db.Credentials
            .Where(credential => credential.VaultId == vaultId && credential.DeletedDate == null
                && credential.Owner != null && credential.Owner.Contains(term))
            .Select(credential => credential.Owner!.Trim())
            .Distinct()
            .OrderBy(name => name)
            .Take(Suggestions.Limit)
            .ToListAsync(cancellationToken);

        return OwnerSuggestions(people, teams, previous);
    }

    private static List<Suggestion> OwnerSuggestions(
        IReadOnlyList<Suggestion> people,
        IReadOnlyList<Suggestion> teams,
        IReadOnlyList<string> previous)
    {
        var names = people.Concat(teams).Select(item => item.Label);
        var labels = previous.Except(names, StringComparer.OrdinalIgnoreCase)
            .Select(name => new Suggestion(name, name, null, "Previous owner"));

        // Interleave the sources so a common name cannot crowd out teams or previous owners.
        var ordered = new[] { people, teams, labels }
            .SelectMany(source => source.Select((item, index) => new { Item = item, Index = index }))
            .OrderBy(match => match.Index)
            .Take(Suggestions.Limit)
            .Select(match => match.Item);

        return [.. ordered];
    }
}
