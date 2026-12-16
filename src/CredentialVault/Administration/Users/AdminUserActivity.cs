namespace CredentialVault;

public sealed record AdminUserActivity(DateTime EventDate, string EventType, string? TargetName, bool Succeeded);
