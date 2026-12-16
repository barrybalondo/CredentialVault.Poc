using System.Net.Mail;

namespace CredentialVault;

public sealed class SmtpSettings
{
    public string Host { get; }

    public int Port { get; }

    public MailAddress From { get; }

    public SmtpSettings(string? host, string? port, string? from)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("Configure Mail:Host.");
        }

        if (!int.TryParse(port, out var number) || number < 1 || number > 65535)
        {
            throw new InvalidOperationException("Configure Mail:Port with a valid SMTP port.");
        }

        if (!MailAddress.TryCreate(from, "Credential Vault", out var sender))
        {
            throw new InvalidOperationException("Configure Mail:From with a sender address.");
        }

        Host = host;
        Port = number;
        From = sender;
    }
}
