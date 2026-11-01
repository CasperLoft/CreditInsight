using System.Globalization;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using Proto = CreditInsight.Analysis.V1;

namespace CreditInsight.Infrastructure.Analysis;

/// <summary>
/// Converts between the application's analysis models and the generated <c>creditinsight.analysis.v1</c> types,
/// so the Protobuf types stay inside Infrastructure.
/// </summary>
internal static class AnalysisContractMapper
{
    public static Proto.AnalysisRequest ToContract(TransactionAnalysisRequest request) => new()
    {
        AnalysisId = request.AnalysisId.ToString(),
        Transactions =
        {
            request.Transactions.Select(transaction => new Proto.Transaction
            {
                TransactionId = transaction.TransactionId,
                AccountId = transaction.AccountId,
                BookingDate = transaction.BookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                AmountMinor = transaction.AmountMinor,
                Currency = transaction.Currency,
                Description = transaction.Description
            })
        }
    };

    public static TransactionAnalysisResult FromContract(Proto.AnalysisResult result)
    {
        if (!Guid.TryParse(result.AnalysisId, out var analysisId))
        {
            throw new TransactionAnalysisException("The analysis service returned an invalid analysis ID.");
        }

        return new TransactionAnalysisResult(
            analysisId,
            FromContract(result.Status),
            FromContract(result.Summary),
            result.Flags.Select(flag => new AnalysisFlag(
                flag.RuleId,
                flag.Explanation,
                FromContract(flag.Severity),
                flag.TransactionIds.ToList())).ToList());
    }

    // An unset message field arrives as null.
    private static AnalysisSummary FromContract(Proto.AnalysisSummary? summary) => summary is null
        ? new AnalysisSummary(0, [])
        : new AnalysisSummary(
            summary.TransactionCount,
            summary.CurrencyTotals.Select(total => new CurrencyTotal(
                total.Currency,
                total.TotalInMinor,
                total.TotalOutMinor)).ToList());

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
