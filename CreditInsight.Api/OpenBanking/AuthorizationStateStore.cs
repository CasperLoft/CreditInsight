using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;

namespace CreditInsight.Api.OpenBanking;

public sealed class AuthorizationStateStore(IMemoryCache cache)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private const string KeyPrefix = "enable-banking-state:";

    public string Create()
    {
        var state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        cache.Set(KeyPrefix + state, true, Lifetime);
        return state;
    }

    public bool Consume(string state)
    {
        if (!cache.TryGetValue(KeyPrefix + state, out _))
        {
            return false;
        }

        cache.Remove(KeyPrefix + state);
        return true;
    }

    public void Remove(string state) => cache.Remove(KeyPrefix + state);
}
