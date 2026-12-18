namespace CredentialVault;

public sealed record TeamInfo(
    Guid Id,
    string Name,
    int CredentialCount,
    bool IsOwner,
    bool IsMember,
    bool IsAdmin,
    IReadOnlyList<TeamMember> People)
{
    public bool CanManageMembers => IsAdmin || IsOwner;

    public bool UseAdminNavigation(bool fromAdmin) => IsAdmin && (fromAdmin || !IsMember);
}
