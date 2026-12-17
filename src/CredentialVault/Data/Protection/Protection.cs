using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;

namespace CredentialVault;

internal sealed class ProtectionException(string message, Exception? cause = null) : CryptographicException(message, cause);

internal static class Protection
{
    public static MasterKeyEnvelope OpenMasterKey(ProtectionSettings settings, out VaultCertificate certificate)
    {
        using var pfx = LoadCertificate(settings);
        certificate = VaultCertificate.From(pfx);

        try
        {
            return WrappedMasterKey.Open(settings.MasterKey, pfx);
        }
        catch (JsonException error)
        {
            throw new ProtectionException("Protection:MasterKey must contain a valid wrapped key document.", error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new ProtectionException("Cannot read Protection:MasterKey. Check the path and read permissions.", error);
        }
    }

    private static X509Certificate2 LoadCertificate(ProtectionSettings settings)
    {
        try
        {
            // IIS workers can load the private key without a persistent user profile.
            return X509CertificateLoader.LoadPkcs12FromFile(
                settings.Certificate, settings.Password, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (CryptographicException error)
        {
            throw new ProtectionException("Cannot open the PFX. Check Protection:Certificate and Protection:Password.", error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new ProtectionException("Cannot read Protection:Certificate. Check the path and read permissions.", error);
        }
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
