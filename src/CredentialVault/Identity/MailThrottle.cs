using Microsoft.Extensions.Caching.Memory;

namespace CredentialVault;

public sealed class MailThrottle(IMemoryCache cache, TimeProvider clock)
{
    private readonly Lock gate = new();

    public bool Allow(string action, string email, string ipAddress)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            var account = (action, "account", email.ToUpperInvariant());
            var address = (action, "ip", ipAddress);
            var byAccount = GetWindow(account, now);
            var byAddress = GetWindow(address, now);
            var codeTooSoon = action == "Code"
                && byAccount.Count > 0
                && now - byAccount.Last() < TimeSpan.FromSeconds(30);

            if (byAccount.Count >= 5 || byAddress.Count >= 30 || codeTooSoon)
            {
                return false;
            }

            byAccount.Enqueue(now);
            byAddress.Enqueue(now);
            cache.Set(account, byAccount, TimeSpan.FromMinutes(15));
            cache.Set(address, byAddress, TimeSpan.FromMinutes(15));

            return true;
        }
    }

    private Queue<DateTimeOffset> GetWindow(object key, DateTimeOffset now)
    {
        var queue = cache.Get<Queue<DateTimeOffset>>(key) ?? new Queue<DateTimeOffset>();

        while (queue.TryPeek(out var first) && first <= now.AddMinutes(-15))
        {
            queue.Dequeue();
        }

        return queue;
    }
}
