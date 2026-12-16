namespace CredentialVault;

public sealed class CredentialEnvironment(string name, string badgeColor)
{
    public const string DefaultName = "Prod";

    public string Name { get; } = name;

    public string BadgeColor { get; } = badgeColor;
}
