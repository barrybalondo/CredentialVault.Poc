namespace CredentialVault;

public sealed record TeamInfo(
    Guid Id,
    string Name,
    int CredentialCount,
    bool IsOwner,
    bool IsMember,
    bool IsAdminView,
    IReadOnlyList<TeamMember> People);
