namespace CredentialVault;

public sealed class ProtectionSettings
{
    public string KeyDirectory { get; }

    public string BackupDirectory { get; }

    public string Certificate { get; }

    public string Password { get; }

    public string MasterKey { get; }

    public ProtectionSettings(
        string? directory,
        string? backup,
        string? certificate,
        string? password,
        string? masterKey)
    {
        KeyDirectory = Path.GetFullPath(Required(directory, "Directory"));
        BackupDirectory = Path.GetFullPath(Required(backup, "Backup"));
        Certificate = Required(certificate, "Certificate");
        Password = Required(password, "Password");
        MasterKey = Path.GetFullPath(Required(masterKey, "MasterKey"));

        if (Path.TrimEndingDirectorySeparator(KeyDirectory).Equals(
            Path.TrimEndingDirectorySeparator(BackupDirectory), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Configure a separate key backup directory.");
        }
    }

    private static string Required(string? value, string name)
    {
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Configure Protection:{name}.")
            : value;
    }
}
