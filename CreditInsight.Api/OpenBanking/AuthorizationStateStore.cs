using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;

namespace CreditInsight.Api.OpenBanking;

public sealed class AuthorizationStateStore(IMemoryCache cache)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    // How long a repeated callback, such as a reload of the page, still gets the first callback's outcome.
    private static readonly TimeSpan OutcomeLifetime = TimeSpan.FromHours(1);
    private const string KeyPrefix = "enable-banking-state:";
    private const string OutcomeKeyPrefix = "enable-banking-outcome:";
    private readonly Lock _gate = new();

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

    /// <summary>
    /// Consumes <paramref name="state"/> and starts <paramref name="complete"/> for it, once. A later call with the
    /// same state gets the same running or finished task, with <c>IsFirst</c> false. Null when the state is unknown,
    /// expired or was consumed without an outcome.
    /// </summary>
    public (Task<T> Outcome, bool IsFirst)? CompleteOnce<T>(string state, Func<Task<T>> complete)
    {
        lock (_gate)
        {
            if (cache.TryGetValue(OutcomeKeyPrefix + state, out Task<T>? outcome) && outcome is not null)
            {
                return (outcome, false);
            }

            if (!Consume(state))
            {
                return null;
            }

            outcome = Task.Run(complete);
            cache.Set(OutcomeKeyPrefix + state, outcome, OutcomeLifetime);
            return (outcome, true);
        }
    }
}
