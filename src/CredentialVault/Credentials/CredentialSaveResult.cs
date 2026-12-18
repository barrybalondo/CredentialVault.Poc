namespace CredentialVault;

public sealed record CredentialSaveResult(Guid Id, bool Changed, bool Conflict = false);
