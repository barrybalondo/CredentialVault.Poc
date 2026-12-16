namespace CredentialVault;

public sealed record AuditFilter(
    int Days,
    string? Category = null,
    Guid? ActorId = null,
    Guid? TargetId = null,
    Guid? CredentialId = null,
    bool? Success = null,
    string? Search = null);
