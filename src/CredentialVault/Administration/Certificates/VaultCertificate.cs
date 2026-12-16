using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CredentialVault;

public sealed record VaultCertificate(
    string Subject,
    string Issuer,
    int KeySize,
    string SerialNumber,
    string Thumbprint,
    DateTimeOffset ValidFrom,
    DateTimeOffset Expires)
{
    public static VaultCertificate From(X509Certificate2 certificate)
    {
        using var rsa = certificate.GetRSAPublicKey() ?? throw new CryptographicException("Expected an RSA certificate.");

        return new VaultCertificate(
            certificate.Subject,
            certificate.Issuer,
            rsa.KeySize,
            certificate.SerialNumber,
            certificate.Thumbprint,
            certificate.NotBefore.ToUniversalTime(),
            certificate.NotAfter.ToUniversalTime());
    }

    public int DaysRemaining(DateTimeOffset now) => Math.Max(0, (int)Math.Ceiling((Expires - now).TotalDays));

    public int? ReminderStage(DateTimeOffset now) => DaysRemaining(now) switch
    {
        0 => 0,
        <= 7 => 7,
        <= 30 => 30,
        <= 60 => 60,
        <= 90 => 90,
        _ => null
    };

    public string Status(DateTimeOffset now)
    {
        if (now < ValidFrom)
        {
            return "Not yet valid";
        }

        return ReminderStage(now) switch
        {
            0 => "Expired",
            null => "Active",
            _ => "Expiring soon"
        };
    }
}
