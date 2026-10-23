using System.Text.Json;

namespace CreditInsight.Application.Abstractions;

/// <summary>
/// Minimal account-information surface used by the Enable Banking proof of concept.
/// Provider payloads intentionally stay unmodelled until the credit domain is defined.
/// </summary>
public interface IEnableBankingApiClient
{
    /// <summary>Returns details of the calling application; succeeds only if the signed JWT is accepted.</summary>
    Task<JsonElement> GetApplicationAsync(CancellationToken cancellationToken = default);

    Task<Uri> StartAuthorizationAsync(string country, string aspspName, string state, CancellationToken cancellationToken = default);

    Task<JsonElement> CreateSessionAsync(string authorizationCode, CancellationToken cancellationToken = default);

    Task<JsonElement> GetTransactionsAsync(
        string accountId,
        DateOnly dateFrom,
        DateOnly dateTo,
        string? continuationKey = null,
        CancellationToken cancellationToken = default);
}
