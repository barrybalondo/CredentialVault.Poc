namespace CredentialVault;

// These validators produce fixed operator messages. Never include configuration values.
internal sealed class SettingsException(string message) : Exception(message);

internal sealed class StartupSettings
{
    public required string Connection { get; init; }
    public required ProtectionSettings Protection { get; init; }
    public required SmtpSettings Smtp { get; init; }
    public required AccountMailSettings Links { get; init; }

    public static StartupSettings Read(IConfiguration config, string contentRoot)
    {
        var errors = new List<string>();

        T? Check<T>(Func<T> read) where T : class
        {
            try
            {
                return read();
            }
            catch (InvalidOperationException error)
            {
                errors.Add(error.Message);
                return null;
            }
        }

        var connection = Check(() => VaultConnection.Configure(config.GetConnectionString("Vault")));
        var smtp = Check(() => new SmtpSettings(config["Mail:Host"], config["Mail:Port"], config["Mail:From"]));
        var links = Check(() => new AccountMailSettings(config["Application:BaseUrl"], contentRoot));
        var keys = config.GetSection("Protection");
        var protection = Check(() => new ProtectionSettings(
            keys["Directory"], keys["Backup"], keys["Certificate"], keys["Password"], keys["MasterKey"]));

        foreach (var name in new[] { "Certificate", "MasterKey" })
        {
            var path = keys[name];
            if (!string.IsNullOrWhiteSpace(path) && !File.Exists(path))
            {
                errors.Add($"Protection:{name} file is missing or inaccessible to the application identity.");
            }
        }

        if (errors.Count > 0)
        {
            throw new SettingsException(string.Join(Environment.NewLine, errors));
        }

        return new StartupSettings { Connection = connection!, Smtp = smtp!, Links = links!, Protection = protection! };
    }
}
