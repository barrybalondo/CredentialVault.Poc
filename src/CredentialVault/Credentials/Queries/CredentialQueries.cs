using Microsoft.EntityFrameworkCore;

namespace CredentialVault;

public sealed class CredentialQueries(VaultDb db, VaultAccess access, TimeProvider clock)
{
    public const int PageSize = 20;

    public DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    public async Task<IReadOnlyDictionary<string, string>> EnvironmentsAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await db.CredentialEnvironments.AsNoTracking().ToListAsync(cancellationToken);

        return EnvironmentChoices(rows);
    }

    public static IReadOnlyDictionary<string, string> EnvironmentChoices(IEnumerable<CredentialEnvironment> rows)
    {
        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        var ordered = rows.OrderByDescending(environment => environment.Name == CredentialEnvironment.DefaultName)
            .ThenByDescending(environment => environment.Name == "Dev")
            .ThenBy(environment => environment.Name, StringComparer.Ordinal);

        foreach (var row in ordered)
        {
            if (string.IsNullOrWhiteSpace(row.Name)
                || row.BadgeColor is not ("primary" or "secondary" or "success" or "danger"
                    or "warning" or "info" or "light" or "dark"))
            {
                throw new InvalidOperationException("Check credential environment names and badge colors in SQL.");
            }

            choices.Add(row.Name, row.BadgeColor);
        }

        if (!choices.ContainsKey(CredentialEnvironment.DefaultName))
        {
            throw new InvalidOperationException("The Prod credential environment is missing. Check the SQL seed.");
        }

        return choices.AsReadOnly();
    }

    public async Task<IReadOnlyList<VaultOption>> VaultsAsync(CancellationToken cancellationToken)
    {
        var userId = access.UserId;

        var vaults = await access.Visible()
            .OrderByDescending(vault => vault.OwnerUserId.HasValue)
            .ThenBy(vault => vault.Name)
            .Select(vault => new VaultOption(
                vault.Id,
                vault.Name,
                role: vault.OwnerUserId != null
                    ? "Owner"
                    : vault.Members.First(member => member.UserId == userId).Role,
                personal: vault.OwnerUserId != null,
                count: db.Credentials.Count(
                    credential => credential.VaultId == vault.Id && credential.DeletedDate == null)))
            .ToListAsync(cancellationToken);

        return vaults.AsReadOnly();
    }

    private IQueryable<Credential> FilteredItems(CredentialFilter filter)
    {
        var query = access.VisibleCredentials().Where(credential => credential.DeletedDate == null);

        if (filter.VaultId.HasValue)
        {
            query = query.Where(credential => credential.VaultId == filter.VaultId);
        }

        if (filter.Search != null)
        {
            query = query.Where(credential => credential.Name.Contains(filter.Search)
                || (credential.Username != null && credential.Username.Contains(filter.Search))
                || (credential.Host != null && credential.Host.Contains(filter.Search))
                || (credential.Url != null && credential.Url.Contains(filter.Search)));
        }

        if (filter.Type != null)
        {
            query = query.Where(credential => credential.Type == filter.Type);
        }

        if (filter.Environment != null)
        {
            query = query.Where(credential => credential.Environment == filter.Environment);
        }

        return query;
    }

    public async Task<IReadOnlyList<Suggestion>?> SuggestionsAsync(
        CredentialFilter filter,
        CancellationToken cancellationToken)
    {
        if (filter.VaultId.HasValue
            && !await access.Visible().AnyAsync(vault => vault.Id == filter.VaultId, cancellationToken))
        {
            return null;
        }

        return await FilteredItems(filter)
            .OrderBy(credential => credential.Name)
            .ThenBy(credential => credential.Id)
            .Take(Suggestions.Limit)
            .Select(credential => new Suggestion(
                credential.Id.ToString(),
                credential.Name,
                credential.Vault.Name + " · " + CredentialInput.Types[credential.Type],
                credential.Environment))
            .ToListAsync(cancellationToken);
    }

    public async Task<CredentialPage?> ListAsync(
        CredentialFilter filter,
        Guid? id,
        int? requestedPage,
        CancellationToken cancellationToken)
    {
        var query = FilteredItems(filter);
        CredentialDetail? selected = null;

        if (id.HasValue)
        {
            selected = await DetailAsync(query, id.Value, cancellationToken);

            if (selected == null)
            {
                return null;
            }
        }

        var total = await query.CountAsync(cancellationToken);
        var number = Math.Clamp(requestedPage ?? 1, 1, Math.Max(1, (total + PageSize - 1) / PageSize));

        // After an edit or deep link, return to the page containing the selected row.
        if (selected != null && total > PageSize && !requestedPage.HasValue)
        {
            var before = await query.CountAsync(
                credential => credential.Name.CompareTo(selected.Name) < 0
                    || (credential.Name == selected.Name && credential.Id.CompareTo(selected.Id) < 0),
                cancellationToken);

            number = before / PageSize + 1;
        }

        var items = await query
            .OrderBy(credential => credential.Name)
            .ThenBy(credential => credential.Id)
            .Skip((number - 1) * PageSize)
            .Take(PageSize)
            .Select(credential => new CredentialRow(
                credential.Id,
                credential.Name,
                credential.Type,
                Subtitle: credential.Type == "Database" && credential.DatabaseName != null
                    ? credential.Host + " / " + credential.DatabaseName
                    : credential.Url ?? credential.Host ?? credential.Username,
                credential.Environment,
                credential.Vault.Name,
                credential.ExpiresDate))
            .ToListAsync(cancellationToken);

        return new CredentialPage(number, total, items.AsReadOnly(), selected);
    }

    private Task<CredentialDetail?> DetailAsync(
        IQueryable<Credential> query,
        Guid id,
        CancellationToken cancellationToken)
    {
        return query.Where(credential => credential.Id == id)
            .Select(credential => new CredentialDetail(
                credential.Id,
                credential.VaultId,
                credential.Name,
                credential.Type,
                credential.Environment,
                credential.Vault.Name,
                credential.Url,
                credential.Host,
                credential.DatabaseName,
                credential.TenantId,
                credential.Username,
                credential.Owner,
                credential.Notes,
                credential.CreatedDate,
                Author: db.Users.Where(user => user.Id == credential.CreatedByUserId)
                    .Select(user => user.DisplayName)
                    .FirstOrDefault(),
                credential.LastRotatedDate,
                credential.ExpiresDate))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<CredentialEdit?> ForEditAsync(Guid id, CancellationToken cancellationToken)
    {
        var editable = access.Editable().Select(vault => vault.Id);

        return db.Credentials
            .Where(credential => credential.Id == id
                && credential.DeletedDate == null
                && editable.Contains(credential.VaultId))
            .Select(credential => new CredentialEdit(
                new CredentialInput
                {
                    Type = credential.Type,
                    Name = credential.Name,
                    VaultId = credential.VaultId,
                    Environment = credential.Environment,
                    Username = credential.Username,
                    Host = credential.Host,
                    Url = credential.Url,
                    DatabaseName = credential.DatabaseName,
                    TenantId = credential.TenantId,
                    Owner = credential.Owner,
                    ExpiresDate = credential.ExpiresDate,
                    Notes = credential.Notes
                },
                CredentialEditSnapshot.VersionOf(credential.SecretEncrypted),
                credential.CreatedDate,
                credential.LastRotatedDate,
                credential.ModifiedDate,
                Modifier: db.Users.Where(user => user.Id == credential.ModifiedByUserId)
                    .Select(user => user.DisplayName)
                    .FirstOrDefault(),
                Author: db.Users.Where(user => user.Id == credential.CreatedByUserId)
                    .Select(user => user.DisplayName)
                    .FirstOrDefault()))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DeletedCredentialRow>> DeletedAsync(CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-30);
        var editable = access.Editable().Select(vault => vault.Id);

        var items = await access.VisibleCredentials().Where(credential => credential.DeletedDate > cutoff)
            .OrderByDescending(credential => credential.DeletedDate)
            .Select(credential => new DeletedCredentialRow(
                credential.Id,
                credential.Name,
                credential.Type,
                credential.Host ?? credential.Url ?? credential.Username,
                credential.Vault.Name,
                credential.DeletedByUserId == access.UserId
                    ? "You"
                    : db.Users.Where(user => user.Id == credential.DeletedByUserId)
                        .Select(user => user.DisplayName)
                        .FirstOrDefault(),
                credential.DeletedDate!.Value,
                editable.Contains(credential.VaultId)))
            .ToListAsync(cancellationToken);

        return items.AsReadOnly();
    }
}
