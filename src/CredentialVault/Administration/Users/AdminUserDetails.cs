namespace CredentialVault;

public sealed record AdminUserDetails(
    Guid Id,
    string DisplayName,
    string Email,
    string? PendingEmail,
    bool EmailConfirmed,
    bool IsDisabled,
    DateTimeOffset? LockoutEnd,
    DateTime? PasswordChanged,
    DateTime? LastSignIn)
{
    public string Email { get; } = Email ?? throw new InvalidOperationException("Missing account email.");
}
