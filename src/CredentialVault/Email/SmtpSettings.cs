using System.Net.Mail;

namespace CredentialVault;

public sealed class SmtpSettings
{
    public string Host { get; }

    public int Port { get; }

    public MailAddress From { get; }

    public SmtpSettings(string? host, string? port, string? from)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(host))
        {
            errors.Add("Configure Mail:Host.");
        }

        if (!int.TryParse(port, out var number) || number < 1 || number > 65535)
        {
            errors.Add("Configure Mail:Port with a valid SMTP port.");
        }

        if (!MailAddress.TryCreate(from, "Credential Vault", out var sender))
        {
            errors.Add("Configure Mail:From with a sender address.");
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
        }

        Host = host!;
        Port = number;
        From = sender!;
    }
}
