using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace CredentialVault;

public sealed class AccountLinks(IDataProtectionProvider protection, TimeProvider clock)
{
    public static int LifetimeHours(AccountLinkType kind) => kind == AccountLinkType.Invite ? 72 : 24;

    private IDataProtector Protector(AccountLinkType kind)
    {
        return protection.CreateProtector("CredentialVault.AccountLinks.v1", kind.ToString());
    }

    public string Issue(AppUser user, AccountLinkType kind)
    {
        var expiry = clock.GetUtcNow().AddHours(LifetimeHours(kind));
        var payload = new AccountLinkPayload(user.Id, user.SecurityStamp, expiry);

        return Protector(kind).Protect(JsonSerializer.Serialize(payload));
    }

    public async Task<AppUser?> ResolveAsync(
        string? token,
        AccountLinkType kind,
        Func<Guid, Task<AppUser?>> load)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 2048)
        {
            return null;
        }

        AccountLinkPayload? payload;

        try
        {
            payload = JsonSerializer.Deserialize<AccountLinkPayload>(Protector(kind).Unprotect(token));
        }
        catch (Exception error) when (error is CryptographicException or JsonException)
        {
            return null;
        }

        if (payload == null || payload.Expiry <= clock.GetUtcNow())
        {
            return null;
        }

        var user = await load(payload.UserId);

        if (user == null
            || user.IsDisabled
            || user.DeletedDate != null
            || user.SecurityStamp != payload.Stamp
            || user.EmailConfirmed == (kind == AccountLinkType.Invite))
        {
            return null;
        }

        return user;
    }
}
