using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace CredentialVault;

public sealed class RememberedEmail(IDataProtectionProvider protection, TimeProvider clock)
{
    private const string Cookie = "__Host-VaultEmail";

    private readonly IDataProtector protector = protection.CreateProtector("CredentialVault.RememberedEmail.v1");

    private sealed record Preference(string Email, DateTimeOffset Expiry);

    public string? Read(HttpRequest request)
    {
        if (request.Cookies[Cookie] is not { Length: > 0 } token)
        {
            return null;
        }

        try
        {
            var preference = JsonSerializer.Deserialize<Preference>(protector.Unprotect(token));

            return preference?.Expiry > clock.GetUtcNow() ? preference.Email : null;
        }
        catch (Exception error) when (error is CryptographicException or JsonException)
        {
            return null;
        }
    }

    public void Set(HttpContext context, string? email)
    {
        var options = new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            Path = "/",
            SameSite = SameSiteMode.Lax
        };

        if (email == null)
        {
            if (context.Request.Cookies.ContainsKey(Cookie))
            {
                context.Response.Cookies.Delete(Cookie, options);
            }

            return;
        }

        var expiry = clock.GetUtcNow().AddDays(30);
        options.Expires = expiry;
        var token = protector.Protect(JsonSerializer.Serialize(new Preference(email, expiry)));

        context.Response.Cookies.Append(Cookie, token, options);
    }
}
