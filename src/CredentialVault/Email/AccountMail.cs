using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace CredentialVault;

public sealed partial class AccountMail(AccountMailSettings settings, EmailSender sender, TimeProvider clock)
{
    public string Link(string page, string token)
    {
        return $"{settings.BaseUrl}/Auth/{page}?token={Uri.EscapeDataString(token)}";
    }

    public static string Render(string template, IReadOnlyDictionary<string, string> values, bool html)
    {
        // Never insert user values in the template's instructional comment. Retain Outlook conditionals.
        template = TemplateInstructions().Replace(template, "");

        return PlaceholderPattern().Replace(
            template,
            match =>
            {
                var value = values[match.Groups[1].Value];

                return html ? WebUtility.HtmlEncode(value) : value;
            });
    }

    internal Task<bool> SendCertificateReminderAsync(
        CertificateRecipient user,
        VaultCertificate certificate,
        DateTimeOffset now)
    {
        var values = CertificateReminderValues(certificate.Expires, now);

        return SendTemplateAsync(user.Email, user.DisplayName, "CertificateReminder", values);
    }

    internal IReadOnlyDictionary<string, string> CertificateReminderValues(DateTimeOffset expiration, DateTimeOffset now)
    {
        var remaining = expiration - now;
        var verb = remaining > TimeSpan.Zero ? "expires" : "expired";
        var date = expiration.UtcDateTime.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
        var time = expiration.UtcDateTime.ToString("h:mm tt 'UTC'", CultureInfo.InvariantCulture);
        var interval = remaining.Days switch
        {
            > 1 => $"{remaining.Days} days remaining",
            1 => "1 day remaining",
            0 when remaining > TimeSpan.Zero => "less than 24 hours remaining",
            0 when remaining == TimeSpan.Zero => "just expired",
            0 => "less than 24 hours ago",
            -1 => "1 day ago",
            _ => $"{-remaining.Days} days ago"
        };

        return new Dictionary<string, string>
        {
            ["Timing"] = $"{verb} on {date}",
            ["Expiration"] = time,
            ["Interval"] = interval,
            ["CertificateUrl"] = $"{settings.BaseUrl}/Admin/Certificates"
        };
    }

    public Task<bool> SendAsync(
        AppUser user,
        string template,
        IReadOnlyDictionary<string, string> values,
        string? recipient = null)
    {
        var address = recipient ?? user.Email ?? throw new InvalidOperationException("Missing recipient email.");

        return SendTemplateAsync(address, user.DisplayName, template, values);
    }

    private async Task<bool> SendTemplateAsync(
        string address,
        string displayName,
        string template,
        IReadOnlyDictionary<string, string> values)
    {
        var subject = template switch
        {
            "CertificateReminder" => $"Credential Vault encryption certificate {values["Timing"]}",
            "VerificationCode" => "Your Credential Vault sign-in code",
            "Invite" => "You've been added to Credential Vault",
            "ResetPassword" => "Reset your Credential Vault password",
            "ConfirmNewEmail" => "Confirm your new email address",
            "EmailChangeNotice" => "Your Credential Vault email is changing",
            _ => throw new ArgumentOutOfRangeException(nameof(template))
        };

        var file = Path.Combine(settings.TemplateDirectory, template);
        var fields = new Dictionary<string, string>(values)
        {
            ["DisplayName"] = displayName,
            ["RequestedAt"] = clock.GetUtcNow().ToString("MMM d, yyyy 'at' HH:mm 'UTC'"),
            ["ChangePasswordUrl"] = $"{settings.BaseUrl}/Account#password"
        };

        var text = Render(await File.ReadAllTextAsync(file + ".txt"), fields, html: false);

        var html = Render(await File.ReadAllTextAsync(file + ".html"), fields, html: true);

        return await sender.SendAsync(recipient: address, subject: subject, text: text, html: html);
    }

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex PlaceholderPattern();

    [GeneratedRegex(@"<!--\s*(?:Subject:|Placeholders)[\s\S]*?-->")]
    private static partial Regex TemplateInstructions();
}
