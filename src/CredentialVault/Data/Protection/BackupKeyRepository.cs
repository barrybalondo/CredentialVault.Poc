using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;

namespace CredentialVault;

// Write a second copy of every encrypted key, including keys created during automatic rotation.
public sealed class BackupKeyRepository(
    DirectoryInfo keys,
    DirectoryInfo backup,
    ILoggerFactory loggerFactory) : IXmlRepository
{
    private readonly FileSystemXmlRepository primary = new(keys, loggerFactory);

    private readonly FileSystemXmlRepository secondary = new(backup, loggerFactory);

    public IReadOnlyCollection<XElement> GetAllElements() => primary.GetAllElements();

    public void StoreElement(XElement element, string friendlyName)
    {
        secondary.StoreElement(element, friendlyName);

        primary.StoreElement(element, friendlyName);
    }
}
