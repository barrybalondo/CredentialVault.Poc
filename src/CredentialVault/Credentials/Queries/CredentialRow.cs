namespace CredentialVault;

public sealed record CredentialRow(
    Guid Id,
    string Name,
    string Type,
    string? Subtitle,
    string Environment,
    string Vault,
    DateOnly? ExpiresDate);
