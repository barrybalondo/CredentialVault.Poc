namespace CredentialVault;

public sealed record CredentialEdit(
    CredentialInput Input,
    string SecretVersion,
    DateTime CreatedDate,
    DateTime? LastRotatedDate,
    DateTime? ModifiedDate,
    string? Modifier,
    string? Author);
