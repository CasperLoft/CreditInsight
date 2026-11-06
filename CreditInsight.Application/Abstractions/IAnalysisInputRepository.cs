using CreditInsight.Application.OpenBanking;

namespace CreditInsight.Application.Abstractions;

/// <summary>
/// Stores the immutable provider input used to request an analysis.
/// </summary>
public interface IAnalysisInputRepository
{
    /// <exception cref="AnalysisInputPersistenceException">The input could not be stored.</exception>
    Task StoreAsync(AnalysisInput analysisInput, CancellationToken cancellationToken = default);

    Task<AnalysisInput?> GetAsync(Guid analysisId, CancellationToken cancellationToken = default);
}
