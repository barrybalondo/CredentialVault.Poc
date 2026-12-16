namespace CredentialVault;

public sealed record AdminTeamRow(
    Guid Id,
    string Name,
    string? Description,
    int MemberCount,
    int CredentialCount,
    bool HasActiveOwner,
    IReadOnlyList<string> Owners)
{
    public IReadOnlyList<string> Owners { get; } = [.. Owners];
}
