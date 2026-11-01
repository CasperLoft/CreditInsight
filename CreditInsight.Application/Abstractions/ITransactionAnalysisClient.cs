using CreditInsight.Application.Analysis;

namespace CreditInsight.Application.Abstractions;

/// <summary>
/// Requests a transaction analysis from the analysis service.
/// </summary>
public interface ITransactionAnalysisClient
{
    /// <exception cref="TransactionAnalysisException">The service failed or returned an unusable result.</exception>
    Task<TransactionAnalysisResult> AnalyseAsync(
        TransactionAnalysisRequest request,
        CancellationToken cancellationToken = default);
}
