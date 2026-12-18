using System.Security.Cryptography;
using System.Text;

namespace CredentialVault;

internal sealed record CredentialEditSnapshot(CredentialInput Input, string SecretVersion)
{
    // Compare the randomized ciphertext, never a hash of the user's password.
    internal static string VersionOf(string encrypted)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(encrypted)));
    }

    public CredentialInput? Merge(CredentialInput submitted, Credential current, bool changingSecret)
    {
        if (changingSecret && SecretVersion != VersionOf(current.SecretEncrypted))
        {
            return null;
        }

        // A move changes who will receive these edits. Require a fresh review.
        if (Input.VaultId != current.VaultId || Input.Type != current.Type)
        {
            return null;
        }

        var conflict = false;

        T Choose<T>(T original, T proposed, T latest)
        {
            var comparer = EqualityComparer<T>.Default;

            if (comparer.Equals(original, proposed))
            {
                return latest;
            }

            if (!comparer.Equals(original, latest) && !comparer.Equals(proposed, latest))
            {
                conflict = true;
            }

            return proposed;
        }

        // Browsers normalize textarea line endings on submission.
        var notes = submitted.Notes?.ReplaceLineEndings("\n") == Input.Notes?.ReplaceLineEndings("\n")
            ? Input.Notes
            : submitted.Notes;
        var merged = submitted with
        {
            Name = Choose(Input.Name, submitted.Name, current.Name),
            Environment = Choose(Input.Environment, submitted.Environment, current.Environment),
            Username = Choose(Input.Username, submitted.Username, current.Username),
            Url = Choose(Input.Url, submitted.UrlForSave(Input.Url), current.Url),
            Host = Choose(Input.Host, submitted.Host, current.Host),
            DatabaseName = Choose(Input.DatabaseName, submitted.DatabaseName, current.DatabaseName),
            TenantId = Choose(Input.TenantId, submitted.TenantId, current.TenantId),
            Owner = Choose(Input.Owner, submitted.Owner, current.Owner),
            Notes = Choose(Input.Notes, notes, current.Notes),
            ExpiresDate = Choose(Input.ExpiresDate, submitted.ExpiresDate, current.ExpiresDate)
        };

        return conflict ? null : merged;
    }
}
