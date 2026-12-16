namespace CredentialVault;

public sealed record AdminUserProfile(
    AdminUserDetails Account,
    string Role,
    string Status,
    IReadOnlyList<string> Providers,
    IReadOnlyList<UserTeamMembership> Teams,
    int PersonalCount,
    int DistinctSecrets,
    IReadOnlyList<AdminUserActivity> Activity);
