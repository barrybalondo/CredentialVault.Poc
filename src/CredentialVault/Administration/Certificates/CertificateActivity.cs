namespace CredentialVault;

public sealed record CertificateActivity(
    DateTimeOffset? LastSuccessfulCheck = null,
    DateTimeOffset? LastReminderSent = null);
