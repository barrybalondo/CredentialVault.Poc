namespace CredentialVault;

public sealed record AdminUserRow(
    Guid Id,
    string Name,
    string Email,
    string Role,
    string Status,
    DateTime? LastSignIn,
    IReadOnlyList<string> Teams)
{
    public IReadOnlyList<string> Teams { get; } = [.. Teams];
}
