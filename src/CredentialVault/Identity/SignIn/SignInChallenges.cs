using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace CredentialVault;

public sealed class SignInChallenges(IMemoryCache cache, TimeProvider clock)
{
    public const int LifetimeMinutes = 10;

    private readonly Lock gate = new();

    public Guid Issue(AppUser user, string code, bool rememberEmail = false)
    {
        var id = Guid.NewGuid();
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(code));
        var challenge = new SignInChallenge(
            UserId: user.Id,
            Stamp: user.SecurityStamp,
            RememberEmail: rememberEmail,
            Issued: clock.GetUtcNow(),
            Digest: [.. digest]);

        lock (gate)
        {
            var previous = cache.Get<Guid>(("active", user.Id));
            cache.Remove(("challenge", previous));

            // Leave the challenge available for a few minutes after expiry so the user can request another code.
            cache.Set(("challenge", id), challenge, TimeSpan.FromMinutes(15));
            cache.Set(("active", user.Id), id, TimeSpan.FromMinutes(15));
        }

        return id;
    }

    public Guid? UserId(Guid id) => cache.Get<SignInChallenge>(("challenge", id))?.UserId;

    internal SignInChallenge? Find(Guid id, AppUser user)
    {
        var challenge = cache.Get<SignInChallenge>(("challenge", id));

        if (challenge == null
            || challenge.UserId != user.Id
            || challenge.Stamp != user.SecurityStamp
            || challenge.Issued.AddMinutes(15) <= clock.GetUtcNow())
        {
            return null;
        }

        return challenge;
    }

    internal SignInChallenge? Consume(Guid id, AppUser user, string code)
    {
        lock (gate)
        {
            var challenge = Find(id, user);

            if (challenge == null || challenge.Issued.AddMinutes(LifetimeMinutes) <= clock.GetUtcNow())
            {
                return null;
            }

            var digest = SHA256.HashData(Encoding.UTF8.GetBytes(code));

            if (!CryptographicOperations.FixedTimeEquals(challenge.Digest.AsSpan(), digest))
            {
                return null;
            }

            cache.Remove(("challenge", id));

            return challenge;
        }
    }
}
