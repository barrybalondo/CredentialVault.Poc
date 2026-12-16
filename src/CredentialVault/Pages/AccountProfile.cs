namespace CredentialVault.Pages;

public sealed record AccountProfile(string DisplayName, string Email, string? PendingEmail, DateTime? LastSignIn);
