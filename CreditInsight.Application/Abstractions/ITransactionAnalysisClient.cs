using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;

namespace CreditInsight.Application.Abstractions;

/// <summary>
/// Requests a transaction analysis from the analysis service, which receives the provider JSON unaltered.
/// </summary>
public interface ITransactionAnalysisClient
{
    /// <exception cref="TransactionAnalysisException">The service failed or returned an unusable result.</exception>
    Task<TransactionAnalysisResult> AnalyseAsync(
        AnalysisInput input,
        CancellationToken cancellationToken = default);
}
