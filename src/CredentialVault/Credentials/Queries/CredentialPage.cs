namespace CredentialVault;

public sealed record CredentialPage(
    int Number,
    int Total,
    IReadOnlyList<CredentialRow> Items,
    CredentialDetail? Selected);
