using System.Text.Json;
using CreditInsight.Application.Abstractions;

namespace CreditInsight.Application.OpenBanking;

/// <summary>
/// Retrieves complete provider input after a successful authorization callback and stores it as one analysis input.
/// </summary>
public sealed class OpenBankingCallbackProcessor(
    IEnableBankingApiClient enableBanking,
    IAnalysisInputRepository analysisInputs,
    TimeProvider clock)
{
    public const string ProviderName = "Enable Banking";

    /// <summary>
    /// Creates the provider session, fetches every transaction page of every authorized account, and stores them
    /// unaltered under <paramref name="analysisId"/>.
    /// </summary>
    /// <returns>The stored input, exactly as persisted.</returns>
    /// <exception cref="EnableBankingApiException">The provider rejected a request.</exception>
    /// <exception cref="AnalysisInputPersistenceException">The input could not be stored.</exception>
    public async Task<AnalysisInput> CollectAsync(
        Guid analysisId,
        string authorizationCode,
        int transactionLookbackDays,
        CancellationToken cancellationToken = default)
    {
        var session = await enableBanking.CreateSessionAsync(authorizationCode, cancellationToken);
        var sessionRetrievedAtUtc = clock.GetUtcNow();
        var dateTo = DateOnly.FromDateTime(sessionRetrievedAtUtc.UtcDateTime);
        var dateFrom = dateTo.AddDays(-transactionLookbackDays);
        var rawProviderResponsePages = new List<RawProviderResponsePage>();

        foreach (var accountId in GetAccountIds(session))
        {
            string? continuationKey = null;
            var pageOrder = 0;
            do
            {
                var page = await enableBanking.GetTransactionsAsync(
                    accountId, dateFrom, dateTo, continuationKey, cancellationToken);
                var retrievedAtUtc = clock.GetUtcNow();

                rawProviderResponsePages.Add(new RawProviderResponsePage(
                    accountId,
                    pageOrder++,
                    page.GetRawText(),
                    retrievedAtUtc));
                continuationKey = GetContinuationKey(page);
            } while (!string.IsNullOrWhiteSpace(continuationKey));
        }

        var analysisInput = new AnalysisInput(
            analysisId,
            ProviderName,
            GetProviderSessionId(session),
            session.GetRawText(),
            sessionRetrievedAtUtc,
            rawProviderResponsePages);
        await analysisInputs.StoreAsync(analysisInput, cancellationToken);

        return analysisInput;
    }

    private static IEnumerable<string> GetAccountIds(JsonElement session)
    {
        if (!session.TryGetProperty("accounts", out var accounts) || accounts.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var account in accounts.EnumerateArray())
        {
            if (account.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(account.GetString()))
            {
                yield return account.GetString()!;
            }
            else if (account.ValueKind == JsonValueKind.Object &&
                     account.TryGetProperty("uid", out var uid) &&
                     uid.ValueKind == JsonValueKind.String &&
                     !string.IsNullOrWhiteSpace(uid.GetString()))
            {
                yield return uid.GetString()!;
            }
        }
    }

    private static string? GetProviderSessionId(JsonElement session) =>
        session.TryGetProperty("session_id", out var sessionId) && sessionId.ValueKind == JsonValueKind.String
            ? sessionId.GetString()
            : null;

    private static string? GetContinuationKey(JsonElement page) =>
        page.TryGetProperty("continuation_key", out var key) && key.ValueKind == JsonValueKind.String
            ? key.GetString()
            : null;
}
