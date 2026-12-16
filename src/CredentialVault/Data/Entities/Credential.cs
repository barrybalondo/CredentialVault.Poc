namespace CredentialVault;

public sealed class Credential
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public Guid VaultId { get; set; }

    public Vault Vault { get; set; } = null!;

    public string Type { get; init; } = "";

    public string Name { get; set; } = "";

    public string? Username { get; set; }

    public string? Url { get; set; }

    public string? Host { get; set; }

    public string? DatabaseName { get; set; }

    public string? TenantId { get; set; }

    public string SecretEncrypted { get; set; } = "";

    public string Environment { get; set; } = "";

    public string? Owner { get; set; }

    public string? Notes { get; set; }

    public DateOnly? ExpiresDate { get; set; }

    public DateTime? LastRotatedDate { get; set; }

    public DateTime CreatedDate { get; init; }

    public Guid CreatedByUserId { get; init; }

    public DateTime? ModifiedDate { get; set; }

    public Guid? ModifiedByUserId { get; set; }

    public DateTime? DeletedDate { get; set; }

    public Guid? DeletedByUserId { get; set; }
}
