namespace CredentialVault;

public sealed record AuditPage(
    IReadOnlyList<AuditEvent> Rows,
    int Total,
    int Number,
    bool IsAdmin,
    string? ItemName,
    bool Limited,
    string? Category)
{
    public const int Size = 25;
}
