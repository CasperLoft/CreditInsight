namespace CreditInsight.Application.OpenBanking;

/// <summary>
/// Immutable provider data collected for one analysis request.
/// </summary>
public sealed record AnalysisInput(
    Guid AnalysisId,
    string ProviderName,
    string? ProviderSessionId,
    string RawProviderSessionJson,
    DateTimeOffset RetrievedAtUtc,
    IReadOnlyList<RawProviderResponsePage> RawProviderResponsePages);

/// <summary>
/// One exact, paginated HTTP response from the provider for an account.
/// This is not an individual bank transaction.
/// </summary>
public sealed record RawProviderResponsePage(
    string AccountId,
    int PageOrder,
    string RawJson,
    DateTimeOffset RetrievedAtUtc);
