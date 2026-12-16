namespace CredentialVault;

public sealed class VaultOption(Guid id, string name, string role, bool personal, int count)
{
    public Guid Id { get; } = id;

    public string Name { get; } = name;

    public string Role { get; } = role;

    public bool Personal { get; } = personal;

    public int Count { get; } = count;

    public bool Editable => Role == "Editor" || Role == "Owner";
}
