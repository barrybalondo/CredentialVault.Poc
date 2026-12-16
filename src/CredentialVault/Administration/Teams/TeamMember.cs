namespace CredentialVault;

public sealed record TeamMember(
    Guid Id,
    string Name,
    string Email,
    string Role,
    bool Pending,
    bool Disabled,
    bool ShowAdminReminder,
    DateTime? LastAccess);
