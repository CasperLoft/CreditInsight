using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using Proto = CreditInsight.Analysis.V1;

namespace CreditInsight.Infrastructure.Analysis;

/// <summary>
/// Converts between the application's analysis models and the generated <c>creditinsight.analysis.v1</c> types,
/// so the Protobuf types stay inside Infrastructure.
/// </summary>
internal static class AnalysisContractMapper
{
    public static Proto.AnalysisRequest ToContract(AnalysisInput input) => new()
    {
        AnalysisId = input.AnalysisId.ToString(),
        ProviderName = input.ProviderName,
        ProviderSessionJson = input.RawProviderSessionJson,
        ProviderResponsePages =
        {
            input.RawProviderResponsePages.Select(page => new Proto.ProviderResponsePage
            {
                AccountId = page.AccountId,
                PageOrder = page.PageOrder,
                RawJson = page.RawJson
            })
        }
    };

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
                flag.TransactionIds.ToList(),
                flag.TransactionReferences.Select(FromContract).ToList())).ToList());
    }

    // entry_reference is proto3 `optional`, so an absent value stays null instead of becoming "".
    private static TransactionReference FromContract(Proto.TransactionReference reference) => new(
        reference.AccountId,
        reference.HasEntryReference ? reference.EntryReference : null,
        reference.PageOrder,
        reference.TransactionIndex);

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
