using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;

namespace CredentialVault;

internal static class Protection
{
    public static MasterKeyEnvelope OpenMasterKey(ProtectionSettings settings, out VaultCertificate certificate)
    {
        using var pfx = X509CertificateLoader.LoadPkcs12FromFile(settings.Certificate, settings.Password);
        certificate = VaultCertificate.From(pfx);

        return WrappedMasterKey.Open(settings.MasterKey, pfx);
    }

    public static void AddVaultProtection(
        this IServiceCollection services,
        string keyDirectory,
        string backupDirectory,
        MasterKeyEnvelope envelope)
    {
        var keys = new DirectoryInfo(keyDirectory);
        var backup = new DirectoryInfo(backupDirectory);
        services.AddDataProtection().SetApplicationName("CredentialVault");
        services.AddSingleton(envelope);
        services.AddOptions<KeyManagementOptions>()
            .Configure<ILoggerFactory>((options, loggerFactory) =>
            {
                options.XmlRepository = new BackupKeyRepository(keys, backup, loggerFactory);
                options.XmlEncryptor = envelope;
            });
    }
}
