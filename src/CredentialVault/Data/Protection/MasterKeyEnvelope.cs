using System.Security.Cryptography;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;

namespace CredentialVault;

internal sealed class MasterKeyEnvelope : IXmlEncryptor, IDisposable
{
    private static ReadOnlySpan<byte> Purpose => "CredentialVault.Keys.v1"u8;

    private readonly byte[] key;

    public MasterKeyEnvelope(ReadOnlySpan<byte> key)
    {
        if (key.Length != 32)
        {
            throw new CryptographicException("Expected a 256-bit master key.");
        }

        this.key = key.ToArray();
    }

    public EncryptedXmlInfo Encrypt(XElement plaintextElement)
    {
        using var stream = new MemoryStream();

        try
        {
            plaintextElement.Save(stream, SaveOptions.DisableFormatting);

            var nonce = RandomNumberGenerator.GetBytes(12);
            var plaintext = stream.GetBuffer().AsSpan(0, checked((int)stream.Length));
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[16];
            using var cipher = new AesGcm(key, tag.Length);
            cipher.Encrypt(nonce, plaintext, ciphertext, tag, Purpose);

            var element = new XElement("vaultKey",
                new XAttribute("version", 1),
                new XAttribute("nonce", Convert.ToBase64String(nonce)),
                new XAttribute("tag", Convert.ToBase64String(tag)),
                Convert.ToBase64String(ciphertext));

            return new EncryptedXmlInfo(element, typeof(VaultKeyDecryptor));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stream.GetBuffer());
        }
    }

    public XElement Decrypt(XElement element)
    {
        if (element.Name != "vaultKey" || (string?)element.Attribute("version") != "1" || element.HasElements)
        {
            throw new CryptographicException("Unsupported XML key format.");
        }

        var nonce = Convert.FromBase64String((string?)element.Attribute("nonce") ?? "");
        var tag = Convert.FromBase64String((string?)element.Attribute("tag") ?? "");
        var ciphertext = Convert.FromBase64String(element.Value);
        var plaintext = new byte[ciphertext.Length];

        try
        {
            using var cipher = new AesGcm(key, 16);
            cipher.Decrypt(nonce, ciphertext, tag, plaintext, Purpose);
            using var stream = new MemoryStream(plaintext);

            return XElement.Load(stream);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public void Dispose() => CryptographicOperations.ZeroMemory(key);
}
