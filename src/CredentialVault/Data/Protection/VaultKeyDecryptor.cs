using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;

namespace CredentialVault;

// Data Protection persists this type name in the ring and activates it with the host's services.
public sealed class VaultKeyDecryptor(IServiceProvider services) : IXmlDecryptor
{
    private readonly MasterKeyEnvelope envelope = services.GetRequiredService<MasterKeyEnvelope>();

    public XElement Decrypt(XElement encryptedElement) => envelope.Decrypt(encryptedElement);
}
