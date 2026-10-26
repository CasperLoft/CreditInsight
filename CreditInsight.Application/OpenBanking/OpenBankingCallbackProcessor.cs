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
    private const string ProviderName = "Enable Banking";

    public async Task<OpenBankingCallbackResult> CompleteAsync(
        string authorizationCode,
        int transactionLookbackDays,
        CancellationToken cancellationToken = default)
    {
        var session = await enableBanking.CreateSessionAsync(authorizationCode, cancellationToken);
        var sessionRetrievedAtUtc = clock.GetUtcNow();
        var dateTo = DateOnly.FromDateTime(sessionRetrievedAtUtc.UtcDateTime);
        var dateFrom = dateTo.AddDays(-transactionLookbackDays);
        var accounts = new List<OpenBankingAccountResult>();
        var rawProviderResponsePages = new List<RawProviderResponsePage>();

        foreach (var accountId in GetAccountIds(session))
        {
            var pages = new List<JsonElement>();
            string? continuationKey = null;
            var pageOrder = 0;
            do
            {
                var page = await enableBanking.GetTransactionsAsync(
                    accountId, dateFrom, dateTo, continuationKey, cancellationToken);
                var retrievedAtUtc = clock.GetUtcNow();

                pages.Add(page);
                rawProviderResponsePages.Add(new RawProviderResponsePage(
                    accountId,
                    pageOrder++,
                    page.GetRawText(),
                    retrievedAtUtc));
                continuationKey = GetContinuationKey(page);
            } while (!string.IsNullOrWhiteSpace(continuationKey));

            accounts.Add(new OpenBankingAccountResult(accountId, pages));
        }

        var analysisId = Guid.NewGuid();
        await analysisInputs.StoreAsync(new AnalysisInput(
            analysisId,
            ProviderName,
            GetProviderSessionId(session),
            session.GetRawText(),
            sessionRetrievedAtUtc,
            rawProviderResponsePages), cancellationToken);

        return new OpenBankingCallbackResult(analysisId, session, accounts);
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

public sealed record OpenBankingCallbackResult(
    Guid AnalysisId,
    JsonElement Session,
    IReadOnlyList<OpenBankingAccountResult> Accounts);

public sealed record OpenBankingAccountResult(string AccountId, IReadOnlyList<JsonElement> RawProviderResponsePages);
