using CreditInsight.Application.Analysis;

namespace CreditInsight.Application.Abstractions;

/// <summary>
/// Stores the result the analysis service returned for a stored analysis input.
/// </summary>
public interface IAnalysisResultRepository
{
    /// <exception cref="AnalysisResultPersistenceException">The result could not be stored.</exception>
    Task StoreAsync(TransactionAnalysisResult result, DateTimeOffset analysedAtUtc, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ClaudeCallDiagnostic>?> GetClaudeCallsAsync(Guid analysisId, CancellationToken cancellationToken = default);

    Task<TransactionAnalysisResult?> GetAsync(Guid analysisId, CancellationToken cancellationToken = default);
}
