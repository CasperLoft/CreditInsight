using CreditInsight.Api.ClaudeCalls;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.Transactions;

namespace CreditInsight.Api.AnalysisDetails;

/// <summary>
/// Everything stored for one analysis, for the developer tools: the result (null until analysis has finished),
/// the transactions in raw-data order and the Claude call diagnostics with the transactions they covered.
/// </summary>
public sealed record AnalysisDetailsResponse(Guid AnalysisId, TransactionAnalysisResult? Result,
    IReadOnlyList<Transaction> Transactions, IReadOnlyList<ClaudeCallView> ClaudeCalls)
{
    public static AnalysisDetailsResponse Create(Guid analysisId, TransactionAnalysisResult? result,
        IReadOnlyList<Transaction> transactions, IReadOnlyList<ClaudeCallDiagnostic> calls) =>
        new(analysisId, result, transactions, ClaudeCallsResponse.Create(analysisId, calls, transactions).Calls);
}
