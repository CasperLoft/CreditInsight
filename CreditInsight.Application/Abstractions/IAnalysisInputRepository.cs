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

    /// <summary>
    /// Deletes the analysis with everything stored for it: its result, its transactions and its raw provider data.
    /// </summary>
    /// <returns>False when no analysis with that ID exists.</returns>
    /// <exception cref="AnalysisInputPersistenceException">The analysis could not be fully deleted.</exception>
    Task<bool> DeleteAsync(Guid analysisId, CancellationToken cancellationToken = default);
}
