namespace CredentialVault;

public sealed class Vault
{
    private readonly List<VaultMember> members = [];

    public Guid Id { get; init; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    public string? Description { get; init; }

    public Guid? OwnerUserId { get; init; }

    public DateTime CreatedDate { get; init; }

    public Guid CreatedByUserId { get; init; }

    public DateTime? DeletedDate { get; set; }

    public IReadOnlyCollection<VaultMember> Members => members.AsReadOnly();
}
