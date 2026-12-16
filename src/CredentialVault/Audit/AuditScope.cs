namespace CredentialVault;

internal sealed record AuditScope(
    IQueryable<AuditEvent> Events,
    bool IsAdmin,
    string? ItemName,
    bool Limited,
    string? Category);
