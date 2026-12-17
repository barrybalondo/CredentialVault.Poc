using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CredentialVault;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class WrappedMasterKey
{
    private static readonly JsonSerializerOptions Options = new() { AllowDuplicateProperties = false };

    public required int Version { get; init; }

    public required string Algorithm { get; init; }

    public required string CertificateThumbprint { get; init; }

    public required byte[] WrappedKey { get; init; }

    public static MasterKeyEnvelope Open(string path, X509Certificate2 certificate)
    {
        using var file = File.OpenRead(path);
        var document = JsonSerializer.Deserialize<WrappedMasterKey>(file, Options);

        if (document is not { Version: 1, Algorithm: "RSA-OAEP-SHA256", WrappedKey: not null })
        {
            throw new ProtectionException("Unsupported Protection:MasterKey format. Expected version 1 and RSA-OAEP-SHA256.");
        }

        if (!certificate.Thumbprint.Equals(document.CertificateThumbprint, StringComparison.OrdinalIgnoreCase))
        {
            throw new ProtectionException("The certificate thumbprint does not match Protection:MasterKey.");
        }

        using var rsa = certificate.GetRSAPrivateKey() ?? throw new ProtectionException("The PFX needs an RSA private key.");
        byte[] key;
        try
        {
            key = rsa.Decrypt(document.WrappedKey, RSAEncryptionPadding.OaepSHA256);
        }
        catch (CryptographicException error)
        {
            throw new ProtectionException("Cannot unwrap the master key. Verify the matching PFX and wrapped file.", error);
        }

        try
        {
            return new MasterKeyEnvelope(key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
