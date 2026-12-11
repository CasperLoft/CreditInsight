namespace CreditInsight.Application.Analysis;

/// <summary>One stored analysis as listed for browsing, without its result or transactions.</summary>
/// <param name="TransactionCount">Normalized transactions stored for the analysis.</param>
/// <param name="Status">The stored result's status, or null while no result has been stored.</param>
/// <param name="AnalysedAtUtc">When the result was stored, or null while no result has been stored.</param>
public sealed record AnalysisOverview(
    Guid AnalysisId,
    string ProviderName,
    DateTimeOffset RetrievedAtUtc,
    int TransactionCount,
    AnalysisStatus? Status,
    DateTimeOffset? AnalysedAtUtc);
