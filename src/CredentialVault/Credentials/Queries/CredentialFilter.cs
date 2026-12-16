namespace CredentialVault;

public sealed record CredentialFilter(Guid? VaultId, string? Search, string? Type, string? Environment);
