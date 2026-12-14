using System.Text.Json.Serialization;

namespace CreditInsight.Application.Analysis;

public sealed record TransactionAnalysisResult(
    Guid AnalysisId,
    AnalysisStatus Status,
    AnalysisSummary Summary,
    IReadOnlyList<AnalysisFlag> Flags)
{
    [JsonIgnore]
    public IReadOnlyList<ClaudeCallDiagnostic> ClaudeCalls { get; init; } = [];

    // Defaults preserve compatibility with results stored before categorization existed.
    public CategorizationStatus CategorizationStatus { get; init; } = CategorizationStatus.Unknown;
    public IReadOnlyList<MerchantCategory> MerchantCategories { get; init; } = [];
    public IReadOnlyList<TransactionCategoryComparison> TransactionCategories { get; init; } = [];
}

public enum CategorizationStatus { Unknown, Complete, Incomplete }

public sealed record MerchantCategory(
    Guid TransactionId, string? MerchantCategoryCode, string Source, VisaMccMatch? VisaMatch,
    string MerchantLabel, string MerchantLabelSource, string Explanation);

public sealed record TransactionCategoryComparison(
    Guid TransactionId, string CategoryUsed, AiTransactionSuggestion? AiSuggestion, string? CategorySource = null);

public sealed record AiTransactionSuggestion(string Category, string Explanation);

public sealed record VisaMccMatch(string Code, string Title, uint PdfPage, string CatalogueEdition);

public enum AnalysisStatus
{
    /// <summary>The service returned no status, or one this version does not know.</summary>
    Unknown,
    Completed,
    InsufficientData
}

/// <param name="CurrencyTotals">One entry per currency present in the transactions, ordered by currency code.</param>
/// <param name="Period">The dates the analysed transactions cover, or null when no transaction has a date.</param>
public sealed record AnalysisSummary(
    int TransactionCount,
    IReadOnlyList<CurrencyTotal> CurrencyTotals,
    AnalysisPeriod? Period);

/// <summary>
/// The first and last date covered by the analysed transactions, both inclusive. Each transaction is dated by its
/// booking date, else its transaction date, else its value date; undated transactions are left out.
/// </summary>
public sealed record AnalysisPeriod(DateOnly Start, DateOnly End);

/// <summary>Money in and out in one currency, in minor units of <paramref name="Currency"/>.</summary>
/// <param name="TotalInMinor">Sum of incoming amounts.</param>
/// <param name="TotalOutMinor">Sum of outgoing amounts as a positive number.</param>
/// <param name="DiscretionaryMinor">Net cash flow, <c>TotalInMinor - TotalOutMinor</c>, as calculated by the
/// Analyser. Negative when more went out than came in. Counts every transaction, including transfers between the
/// applicant's own accounts; <paramref name="Budget"/> holds the categorized figures.</param>
/// <param name="Budget">The budget from the transaction categories, or null in results stored before the Analyser
/// returned one.</param>
public sealed record CurrencyTotal(
    string Currency,
    long TotalInMinor,
    long TotalOutMinor,
    long DiscretionaryMinor,
    CurrencyBudget? Budget = null);

/// <summary>
/// The budget in one currency over the analysed period, from the transaction categories, in minor units of the
/// currency. Transfers between the applicant's own accounts, refunds and gambling winnings count nowhere.
/// </summary>
/// <param name="IncomeMinor">Credits in an income category.</param>
/// <param name="FixedCostsMinor">Debits in a fixed-cost category, such as rent, utilities and insurance.</param>
/// <param name="VariableSpendingMinor">All other debits counted as spending, including uncategorized ones.</param>
/// <param name="DisposableMinor"><c>IncomeMinor - FixedCostsMinor</c>.</param>
/// <param name="RemainingMinor"><c>IncomeMinor - FixedCostsMinor - VariableSpendingMinor</c>: what is left after
/// all spending.</param>
public sealed record CurrencyBudget(
    long IncomeMinor,
    long FixedCostsMinor,
    long VariableSpendingMinor,
    long DisposableMinor,
    long RemainingMinor);

/// <summary>A finding raised by a rule, with the transactions that caused it.</summary>
/// <param name="TransactionIds">IDs of the stored transactions that caused the flag
/// (<c>Transaction.TransactionId</c>). Flags never carry provider page positions.</param>
public sealed record AnalysisFlag(
    string RuleId,
    string Explanation,
    string Reason,
    FlagSeverity Severity,
    IReadOnlyList<Guid> TransactionIds);

public enum FlagSeverity
{
    /// <summary>The service returned no severity, or one this version does not know.</summary>
    Unknown,
    Low,
    Medium,
    High
}

public sealed record ClaudeCallDiagnostic(
    string StartedAtUtc, string Model, string PromptVersion, long DurationMs, int? HttpStatus,
    string FailureType, long? InputTokens, long? OutputTokens, string RequestBody, string ResponseBody,
    IReadOnlyList<ClaudeInputDecision> Inputs);

public sealed record ClaudeInputDecision(int InputId, IReadOnlyList<string> TransactionIds,
    string MerchantDecision, string CategoryDecision);
