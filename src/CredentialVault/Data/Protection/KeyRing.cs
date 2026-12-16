using System.Security.Cryptography;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.KeyManagement;

namespace CredentialVault;

internal static class KeyRing
{
    private static readonly XNamespace ProtectionNamespace = "http://schemas.asp.net/2015/03/dataProtection";

    public static void Validate(IKeyManager manager, string directory, string backup)
    {
        var files = Directory.Exists(directory) ? Directory.GetFiles(directory, "*.xml") : [];
        var count = 0;

        foreach (var file in files)
        {
            var element = XElement.Load(file);

            if (element.Name == "revocation")
            {
                continue;
            }

            var secret = element.Descendants(ProtectionNamespace + "encryptedSecret").Single();
            var decryptor = (string?)secret.Attribute("decryptorType");

            if (element.Name != "key" || decryptor == null
                || !decryptor.StartsWith(typeof(VaultKeyDecryptor).FullName + ",", StringComparison.Ordinal))
            {
                throw new CryptographicException("Unexpected key protection mode.");
            }

            count++;
        }

        if (count == 0)
        {
            if (files.Length > 0
                || (Directory.Exists(backup) && Directory.EnumerateFiles(backup, "*.xml").Any()))
            {
                throw new InvalidOperationException("Missing primary key ring.");
            }

            return;
        }

        // GetAllKeys can skip malformed entries. Force lazy decryptors to run before accepting writes.
        var keys = manager.GetAllKeys();

        if (keys.Count != count || keys.Any(key => key.CreateEncryptor() == null))
        {
            throw new CryptographicException("Cannot open the complete key ring.");
        }
    }
}
