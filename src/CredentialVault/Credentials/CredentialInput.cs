using System.ComponentModel.DataAnnotations;
using System.Net;

namespace CredentialVault;

public sealed record CredentialInput : IValidatableObject
{
    public static IReadOnlyDictionary<string, string> Types { get; } = new Dictionary<string, string>
    {
        ["Website"] = "Website",
        ["Database"] = "Database",
        ["ApiKey"] = "API key",
        ["Account"] = "Account",
        ["OAuthClient"] = "OAuth client"
    }.AsReadOnly();

    [Required]
    public string Type { get; init; } = "Website";

    [Required(ErrorMessage = "Enter a name."), StringLength(200, ErrorMessage = "Use 200 characters or fewer.")]
    public string Name { get; init; } = "";

    public Guid VaultId { get; init; }

    [Required(ErrorMessage = "Choose an environment."), StringLength(20, ErrorMessage = "Choose an available environment.")]
    public string Environment { get; init; } = "";

    [StringLength(256, ErrorMessage = "Use 256 characters or fewer.")]
    public string? Username { get; init; }

    public string? Url { get; init; }

    [StringLength(255, ErrorMessage = "Use 255 characters or fewer.")]
    public string? Host { get; init; }

    [StringLength(128, ErrorMessage = "Use 128 characters or fewer.")]
    public string? DatabaseName { get; init; }

    [StringLength(64, ErrorMessage = "Use 64 characters or fewer.")]
    public string? TenantId { get; init; }

    [StringLength(200, ErrorMessage = "Use 200 characters or fewer.")]
    public string? Owner { get; init; }

    public string? Notes { get; init; }

    public DateOnly? ExpiresDate { get; init; }

    public static string SecretLabel(string type) => type switch
    {
        "ApiKey" => "Token",
        "OAuthClient" => "Client secret",
        _ => "Password"
    };

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Type == null || !Types.ContainsKey(Type))
        {
            yield return new ValidationResult("Choose a credential type.", [nameof(Type)]);
        }

        if (VaultId == Guid.Empty)
        {
            yield return new ValidationResult("Choose a vault.", [nameof(VaultId)]);
        }

        var url = UrlForSave();

        if (Type == "Website" && url == null)
        {
            yield return new ValidationResult("Enter a URL.", [nameof(Url)]);
        }
        else if (url?.Length > 500)
        {
            yield return new ValidationResult("Use 500 characters or fewer, including the scheme.", [nameof(Url)]);
        }
        else if (url != null && !IsSafeUrl(url))
        {
            yield return new ValidationResult(
                "Enter a host or an HTTP or HTTPS URL without embedded credentials.",
                [nameof(Url)]);
        }

        if (Type == "Database" && string.IsNullOrWhiteSpace(Host))
        {
            yield return new ValidationResult("Enter the database server.", [nameof(Host)]);
        }

        if (Type == "OAuthClient" && string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationResult("Enter the tenant ID.", [nameof(TenantId)]);
        }

        if (Type == "OAuthClient" && string.IsNullOrWhiteSpace(Username))
        {
            yield return new ValidationResult("Enter the client ID.", [nameof(Username)]);
        }
    }

    internal string? UrlForSave(string? storedUrl = null)
    {
        if ((Type != "Website" && Type != "ApiKey") || string.IsNullOrWhiteSpace(Url))
        {
            return null;
        }

        var value = Url.Trim();

        // Editing another field must not complete or otherwise rewrite an older saved address.
        if (value == storedUrl?.Trim())
        {
            return storedUrl;
        }

        if (HasHttpScheme(value))
        {
            return value;
        }

        var completed = $"https://{value}";

        return IsSafeUrl(completed) ? completed : value;
    }

    internal static bool IsHttpUrl(string? value)
    {
        return value?.TrimStart().StartsWith("http://", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static bool HasHttpScheme(string value)
    {
        return value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || IsHttpUrl(value);
    }

    internal static bool IsSafeUrl(string value)
    {
        if (!HasHttpScheme(value)
            || value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || character == '\\'))
        {
            return false;
        }

        // Uri accepts empty user info and empty ports. Check the original authority before parsing.
        var authority = value.AsSpan(value.IndexOf("://", StringComparison.Ordinal) + 3);
        var end = authority.IndexOfAny('/', '?', '#');

        if (end >= 0)
        {
            authority = authority[..end];
        }

        if (authority.IsEmpty
            || authority.Contains('@')
            || authority[^1] == ':'
            || !Uri.TryCreate(value, UriKind.Absolute, out var url)
            || url.UserInfo.Length != 0)
        {
            return false;
        }

        if (url.HostNameType != UriHostNameType.Dns)
        {
            return url.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6;
        }

        // Uri can classify an invalid dotted IP address as a DNS name.
        var host = url.Host.TrimEnd('.');

        return host.Any(character => character != '.' && !char.IsAsciiDigit(character))
            || IPAddress.TryParse(host, out _);
    }

    public void ApplyTo(Credential item)
    {
        item.Name = Name;
        item.VaultId = VaultId;
        item.Environment = Environment;
        item.Username = Type == "ApiKey" ? null : Username;
        item.Host = Type == "Database" || Type == "Account" ? Host : null;
        item.Url = UrlForSave(item.Url);
        item.DatabaseName = Type == "Database" ? DatabaseName : null;
        item.TenantId = Type == "OAuthClient" ? TenantId : null;
        item.Owner = Owner;
        item.Notes = Notes;
        item.ExpiresDate = ExpiresDate;
    }
}
