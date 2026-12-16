namespace CredentialVault;

public sealed record CredentialEdit(
    CredentialInput Input,
    DateTime CreatedDate,
    DateTime? LastRotatedDate,
    DateTime? ModifiedDate,
    string? Modifier,
    string? Author);
