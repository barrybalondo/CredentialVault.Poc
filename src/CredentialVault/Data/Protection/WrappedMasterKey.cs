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

        if (document is not { Version: 1, Algorithm: "RSA-OAEP-SHA256", WrappedKey: not null }
            || !certificate.Thumbprint.Equals(document.CertificateThumbprint, StringComparison.OrdinalIgnoreCase))
        {
            throw new CryptographicException("Unsupported master key file or certificate mismatch.");
        }

        using var rsa = certificate.GetRSAPrivateKey() ?? throw new CryptographicException("Missing RSA key.");
        var key = rsa.Decrypt(document.WrappedKey, RSAEncryptionPadding.OaepSHA256);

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
