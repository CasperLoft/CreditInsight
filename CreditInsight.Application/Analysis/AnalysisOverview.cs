namespace CreditInsight.Application.Analysis;

/// <summary>One stored analysis as listed for browsing, without its result or transactions.</summary>
/// <param name="AccountHolderName">The holder name of the authorized accounts, or null when the bank gave none or the
/// analysis was stored before holder names were kept.</param>
/// <param name="TransactionCount">Normalized transactions stored for the analysis.</param>
/// <param name="Status">The stored result's status, or null while no result has been stored.</param>
/// <param name="AnalysedAtUtc">When the result was stored, or null while no result has been stored.</param>
public sealed record AnalysisOverview(
    Guid AnalysisId,
    string ProviderName,
    string? AccountHolderName,
    DateTimeOffset RetrievedAtUtc,
    int TransactionCount,
    AnalysisStatus? Status,
    DateTimeOffset? AnalysedAtUtc);
