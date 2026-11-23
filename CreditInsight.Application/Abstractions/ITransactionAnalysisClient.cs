using CreditInsight.Application.Analysis;
using CreditInsight.Application.Transactions;

namespace CreditInsight.Application.Abstractions;

/// <summary>
/// Requests a transaction analysis from the analysis service. The service receives normalized transactions only,
/// never provider JSON.
/// </summary>
public interface ITransactionAnalysisClient
{
    /// <exception cref="TransactionAnalysisException">The service failed or returned an unusable result.</exception>
    Task<TransactionAnalysisResult> AnalyseAsync(
        Guid analysisId,
        IReadOnlyList<Transaction> transactions,
        CancellationToken cancellationToken = default);
}
