namespace CredentialVault;

public sealed class VaultMember
{
    public Guid VaultId { get; init; }

    public Guid UserId { get; init; }

    public string Role { get; set; } = "";

    public Guid AddedByUserId { get; init; }

    public DateTime AddedDate { get; init; }

    public Vault Vault { get; private set; } = null!;

    public AppUser User { get; private set; } = null!;
}
