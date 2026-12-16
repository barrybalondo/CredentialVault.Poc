namespace CredentialVault;

internal sealed record AccountLinkPayload(Guid UserId, string? Stamp, DateTimeOffset Expiry);
