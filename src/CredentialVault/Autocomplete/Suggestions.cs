using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public static class Suggestions
{
    public const int Limit = 8;

    public static bool CanSearch([NotNullWhen(true)] string? term)
        => term is { Length: <= 500 } && term.Count(character => !char.IsWhiteSpace(character)) >= 2;

    internal static IQueryable<AppUser> MatchingPeople(IQueryable<AppUser> candidates, string term)
    {
        return candidates
            .Where(user => user.DisplayName.Contains(term) || user.Email!.Contains(term))
            .OrderBy(user => user.DisplayName)
            .ThenBy(user => user.Email)
            .Take(Limit);
    }

    internal static Task<List<Suggestion>> PeopleAsync(
        IQueryable<AppUser> candidates,
        string term,
        CancellationToken cancellationToken,
        IQueryable<Guid>? visibleAdmins = null)
    {
        var includeAdminReminder = visibleAdmins != null;

        return MatchingPeople(candidates, term)
            .Select(user => new Suggestion(
                user.Id.ToString(),
                user.DisplayName,
                user.Email,
                user.EmailConfirmed ? null : "Pending")
            {
                ShowAdminReminder = includeAdminReminder && visibleAdmins!.Contains(user.Id)
            })
            .ToListAsync(cancellationToken);
    }
}
