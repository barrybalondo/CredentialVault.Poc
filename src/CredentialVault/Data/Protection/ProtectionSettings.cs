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
        var errors = new List<string>();
        string FullPath(string? value, string name)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                try
                {
                    return Path.GetFullPath(value);
                }
                catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    // Never include user-provided paths in startup diagnostics.
                }
            }

            errors.Add($"Configure Protection:{name} with a valid path.");
            return "";
        }

        KeyDirectory = FullPath(directory, "Directory");
        BackupDirectory = FullPath(backup, "Backup");
        Certificate = FullPath(certificate, "Certificate");
        MasterKey = FullPath(masterKey, "MasterKey");
        if (string.IsNullOrWhiteSpace(password))
        {
            errors.Add("Configure Protection:Password with the PFX password.");
        }

        Password = password ?? "";

        if (KeyDirectory.Length > 0 && Path.TrimEndingDirectorySeparator(KeyDirectory).Equals(
            Path.TrimEndingDirectorySeparator(BackupDirectory), StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Configure a separate Protection:Backup directory.");
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
        }
    }
}
