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
