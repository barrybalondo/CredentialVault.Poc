namespace CredentialVault;

public sealed class AuditEvent(
    Guid id,
    DateTime eventDate,
    Guid? actorUserId,
    string actorName,
    string actorEmail,
    string actorRole,
    string category,
    string eventType,
    bool succeeded,
    string? failureReason,
    string? targetType,
    Guid? targetId,
    string? targetName,
    Guid? vaultId,
    bool personal,
    string? details,
    string ipAddress,
    string userAgent)
{
    public Guid Id { get; } = id;

    public DateTime EventDate { get; } = eventDate;

    public Guid? ActorUserId { get; } = actorUserId;

    public string ActorName { get; } = actorName;

    public string ActorEmail { get; } = actorEmail;

    public string ActorRole { get; } = actorRole;

    public string Category { get; } = category;

    public string EventType { get; } = eventType;

    public bool Succeeded { get; } = succeeded;

    public string? FailureReason { get; } = failureReason;

    public string? TargetType { get; } = targetType;

    public Guid? TargetId { get; } = targetId;

    public string? TargetName { get; } = targetName;

    public Guid? VaultId { get; } = vaultId;

    public bool Personal { get; } = personal;

    public string? Details { get; } = details;

    public string IpAddress { get; } = ipAddress;

    public string UserAgent { get; } = userAgent;
}
