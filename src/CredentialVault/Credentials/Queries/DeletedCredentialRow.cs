namespace CredentialVault;

public sealed record DeletedCredentialRow(
    Guid Id,
    string Name,
    string Type,
    string? Subtitle,
    string Vault,
    string? DeletedBy,
    DateTime Deleted,
    bool CanRestore);
