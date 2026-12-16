namespace CredentialVault;

public sealed record CredentialDetail(
    Guid Id,
    Guid VaultId,
    string Name,
    string Type,
    string Environment,
    string Vault,
    string? Url,
    string? Host,
    string? DatabaseName,
    string? TenantId,
    string? Username,
    string? Owner,
    string? Notes,
    DateTime CreatedDate,
    string? Author,
    DateTime? LastRotatedDate,
    DateOnly? ExpiresDate);
