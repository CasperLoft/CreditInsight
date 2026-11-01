namespace CreditInsight.Application.Analysis;

/// <summary>
/// The transactions of one analysis input, sent to the analysis service.
/// </summary>
public sealed record TransactionAnalysisRequest(
    Guid AnalysisId,
    IReadOnlyList<NormalisedTransaction> Transactions);

/// <summary>
/// A provider-neutral bank transaction. <see cref="TransactionId"/> is stable, so flags can point back to it.
/// </summary>
/// <param name="AmountMinor">In minor units; positive for money in, negative for money out.</param>
/// <param name="Currency">ISO 4217 code, e.g. "DKK".</param>
public sealed record NormalisedTransaction(
    string TransactionId,
    string AccountId,
    DateOnly BookingDate,
    long AmountMinor,
    string Currency,
    string Description);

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
public sealed record AnalysisFlag(
    string RuleId,
    string Explanation,
    FlagSeverity Severity,
    IReadOnlyList<string> TransactionIds);

public enum FlagSeverity
{
    /// <summary>The service returned no severity, or one this version does not know.</summary>
    Unknown,
    Low,
    Medium,
    High
}
