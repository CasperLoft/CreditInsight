namespace CreditInsight.Application.Analysis;

public sealed record TransactionAnalysisResult(
    Guid AnalysisId,
    AnalysisStatus Status,
    AnalysisSummary Summary,
    IReadOnlyList<AnalysisFlag> Flags);

public enum AnalysisStatus
{
    /// <summary>The service returned no status, or one this version does not know.</summary>
    Unknown,
    Completed,
    InsufficientData
}

public sealed record AnalysisSummary(int TransactionCount, IReadOnlyList<CurrencyTotal> CurrencyTotals);

/// <param name="TotalOutMinor">Sum of outgoing amounts as a positive number.</param>
public sealed record CurrencyTotal(string Currency, long TotalInMinor, long TotalOutMinor);

/// <summary>A finding raised by a rule, with the transactions that caused it.</summary>
/// <param name="TransactionIds">Legacy provider entry references, only for transactions that have one.</param>
/// <param name="TransactionReferences">Complete references to the transactions that caused the flag.</param>
public sealed record AnalysisFlag(
    string RuleId,
    string Explanation,
    string Reason,
    FlagSeverity Severity,
    IReadOnlyList<string> TransactionIds,
    IReadOnlyList<TransactionReference> TransactionReferences);

/// <summary>
/// Identifies a transaction in the stored provider data. <paramref name="EntryReference"/> is the provider's own
/// reference and is preferred; when it is null, the account and positions identify the transaction only within
/// the unchanged stored pages.
/// </summary>
/// <param name="PageOrder">Zero-based page within the account, as in <c>RawProviderResponsePage.PageOrder</c>.</param>
/// <param name="TransactionIndex">Zero-based position of the transaction within that page.</param>
public sealed record TransactionReference(
    string AccountId,
    string? EntryReference,
    int PageOrder,
    int TransactionIndex);

public enum FlagSeverity
{
    /// <summary>The service returned no severity, or one this version does not know.</summary>
    Unknown,
    Low,
    Medium,
    High
}
