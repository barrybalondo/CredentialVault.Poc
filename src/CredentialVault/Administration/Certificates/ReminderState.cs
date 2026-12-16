namespace CredentialVault;

internal sealed record ReminderState(
    HashSet<string> Sent,
    Dictionary<string, CertificateActivity> Certificates)
{
    public CertificateActivity ActivityFor(string fingerprint)
        => Certificates.GetValueOrDefault(fingerprint) ?? new CertificateActivity();
}
