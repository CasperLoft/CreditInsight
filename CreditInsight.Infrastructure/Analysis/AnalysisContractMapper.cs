using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.Transactions;
using System.Globalization;
using Proto = CreditInsight.Analysis.V1;

namespace CreditInsight.Infrastructure.Analysis;

/// <summary>
/// Converts between the application's analysis models and the generated <c>creditinsight.analysis.v1</c> types,
/// so the Protobuf types stay inside Infrastructure.
/// </summary>
internal static class AnalysisContractMapper
{
    public static Proto.AnalysisRequest ToContract(Guid analysisId, IReadOnlyList<Transaction> transactions, bool aiFallbackEnabled) => new()
    {
        AnalysisId = analysisId.ToString(),
        AiFallbackEnabled = aiFallbackEnabled,
        Transactions = { transactions.Select(ToContract) }
    };

    // Provenance is audit-only and deliberately has no field in the contract.
    private static Proto.Transaction ToContract(Transaction transaction)
    {
        var contract = new Proto.Transaction
        {
            TransactionId = transaction.TransactionId.ToString(),
            AccountId = transaction.AccountId,
            AmountMinor = transaction.AmountMinor,
            Currency = transaction.Currency,
            Direction = transaction.Direction == TransactionDirection.Credit
                ? Proto.TransactionDirection.Credit
                : Proto.TransactionDirection.Debit,
            RemittanceInformation = { transaction.RemittanceInformation }
        };

        // Optional proto3 strings throw on null, so an absent value is simply left unset.
        if (transaction.BookingDate is { } bookingDate) contract.BookingDate = FormatDate(bookingDate);
        if (transaction.TransactionDate is { } transactionDate) contract.TransactionDate = FormatDate(transactionDate);
        if (transaction.ValueDate is { } valueDate) contract.ValueDate = FormatDate(valueDate);
        if (transaction.Counterparty is not null) contract.Counterparty = transaction.Counterparty;
        if (transaction.EntryReference is not null) contract.EntryReference = transaction.EntryReference;
        if (transaction.MerchantCategoryCode is not null) contract.MerchantCategoryCode = transaction.MerchantCategoryCode;
        return contract;
    }

    private static string FormatDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static TransactionAnalysisResult FromContract(Proto.AnalysisResult result)
    {
        if (!Guid.TryParse(result.AnalysisId, out var analysisId))
        {
            throw new TransactionAnalysisException(
                TransactionAnalysisFailure.InvalidResponse,
                "The analysis service returned an invalid analysis ID.");
        }

        return new TransactionAnalysisResult(
            analysisId,
            FromContract(result.Status),
            FromContract(result.Summary),
            result.Flags.Select(flag => new AnalysisFlag(
                flag.RuleId,
                flag.Explanation,
                flag.Reason,
                FromContract(flag.Severity),
                flag.TransactionIds.Select(ParseTransactionId).ToList())).ToList())
        {
            ClaudeCalls = result.ClaudeCalls.Select(call => new ClaudeCallDiagnostic(
                call.StartedAtUtc, call.Model, call.PromptVersion, call.DurationMs,
                call.HasHttpStatus ? call.HttpStatus : null, call.FailureType,
                call.HasInputTokens ? call.InputTokens : null, call.HasOutputTokens ? call.OutputTokens : null,
                call.RequestBody, call.ResponseBody,
                call.Inputs.Select(input => new ClaudeInputDecision(input.InputId, input.TransactionIds.ToList(),
                    input.MerchantDecision, input.CategoryDecision)).ToList())).ToList(),
            CategorizationStatus = result.CategorizationStatus switch
            {
                Proto.CategorizationStatus.Complete => CategorizationStatus.Complete,
                Proto.CategorizationStatus.Incomplete => CategorizationStatus.Incomplete,
                _ => CategorizationStatus.Unknown
            },
            MerchantCategories = result.MerchantCategories.Select(category => new MerchantCategory(
                ParseTransactionId(category.DescriptorId),
                category.HasMerchantCategoryCode ? category.MerchantCategoryCode : null,
                category.Source.ToString(),
                category.VisaMccMatch is { } visa ? new VisaMccMatch(visa.Code, visa.Title, visa.PdfPage, visa.CatalogueEdition) : null,
                category.MerchantLabel.ToString(), category.MerchantLabelSource.ToString(), category.Explanation)).ToList(),
            TransactionCategories = result.TransactionCategories.Select(category => new TransactionCategoryComparison(
                ParseTransactionId(category.TransactionId), category.CategoryUsed,
                category.AiSuggestion is { } suggestion
                    ? new AiTransactionSuggestion(suggestion.Category, suggestion.Explanation)
                    : null,
                category.CategorySource switch
                {
                    Proto.TransactionCategorySource.Rule => "Rule",
                    Proto.TransactionCategorySource.Mcc => "Mcc",
                    Proto.TransactionCategorySource.Ai => "Ai",
                    Proto.TransactionCategorySource.Unknown => "Unknown",
                    _ => null
                })).ToList()
        };
    }

    private static Guid ParseTransactionId(string transactionId) =>
        Guid.TryParse(transactionId, out var id)
            ? id
            : throw new TransactionAnalysisException(
                TransactionAnalysisFailure.InvalidResponse,
                "The analysis service returned a flag with an invalid transaction ID.");

    // An unset message field arrives as null.
    private static AnalysisSummary FromContract(Proto.AnalysisSummary? summary) => summary is null
        ? new AnalysisSummary(0, [], null)
        : new AnalysisSummary(
            summary.TransactionCount,
            summary.CurrencyTotals.Select(total => new CurrencyTotal(
                total.Currency,
                total.TotalInMinor,
                total.TotalOutMinor,
                total.DiscretionaryMinor,
                new CurrencyBudget(
                    total.IncomeMinor,
                    total.FixedCostsMinor,
                    total.VariableSpendingMinor,
                    total.DisposableMinor,
                    total.RemainingMinor))).ToList(),
            PeriodFromContract(summary));

    // The contract sets both dates or neither; anything else is a broken response, not a partial period.
    private static AnalysisPeriod? PeriodFromContract(Proto.AnalysisSummary summary)
    {
        if (!summary.HasPeriodStart && !summary.HasPeriodEnd)
        {
            return null;
        }

        if (summary.HasPeriodStart && summary.HasPeriodEnd &&
            TryParseDate(summary.PeriodStart, out var start) &&
            TryParseDate(summary.PeriodEnd, out var end) &&
            start <= end)
        {
            return new AnalysisPeriod(start, end);
        }

        throw new TransactionAnalysisException(
            TransactionAnalysisFailure.InvalidResponse,
            "The analysis service returned an invalid period.");
    }

    private static bool TryParseDate(string value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    // v1 may gain enum values, so values this version does not know map to Unknown instead of failing.
    private static AnalysisStatus FromContract(Proto.AnalysisStatus status) => status switch
    {
        Proto.AnalysisStatus.Completed => AnalysisStatus.Completed,
        Proto.AnalysisStatus.InsufficientData => AnalysisStatus.InsufficientData,
        _ => AnalysisStatus.Unknown
    };

    private static FlagSeverity FromContract(Proto.FlagSeverity severity) => severity switch
    {
        Proto.FlagSeverity.Low => FlagSeverity.Low,
        Proto.FlagSeverity.Medium => FlagSeverity.Medium,
        Proto.FlagSeverity.High => FlagSeverity.High,
        _ => FlagSeverity.Unknown
    };
}
