using System.Net.Mail;
using System.Net.Mime;
using System.Text;

namespace CredentialVault;

public sealed class EmailSender(SmtpSettings settings, ILogger<EmailSender> log)
{
    public async Task<bool> SendAsync(string recipient, string subject, string text, string html)
    {
        using var message = new MailMessage();
        message.From = settings.From;
        message.To.Add(new MailAddress(recipient));
        message.Subject = subject;
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
            text,
            Encoding.UTF8,
            MediaTypeNames.Text.Plain));
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
            html,
            Encoding.UTF8,
            MediaTypeNames.Text.Html));

        using var smtp = new SmtpClient(settings.Host, settings.Port);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        try
        {
            await smtp.SendMailAsync(message, timeout.Token);

            return true;
        }
        catch (Exception exception) when (exception is SmtpException or OperationCanceledException)
        {
            // SMTP diagnostic text may include addresses or message contents.
            var reason = exception is SmtpException smtpError ? smtpError.StatusCode.ToString() : "Timeout";

            log.LogError("Email delivery failed ({Reason}).", reason);

            return false;
        }
    }
}
