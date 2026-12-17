namespace CredentialVault;

public sealed class AccountMailSettings
{
    public string BaseUrl { get; }

    public string TemplateDirectory { get; }

    public AccountMailSettings(string? baseUrl, string contentRootPath)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0
            || uri.Query.Length != 0
            || uri.Fragment.Length != 0)
        {
            throw new InvalidOperationException("Application:BaseUrl must be an absolute HTTPS URL without credentials, a query or a fragment.");
        }

        BaseUrl = baseUrl.TrimEnd('/');
        TemplateDirectory = Path.Combine(contentRootPath, "Email", "Templates");
    }
}
