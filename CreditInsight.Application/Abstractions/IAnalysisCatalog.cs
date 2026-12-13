using CreditInsight.Application.Analysis;

namespace CreditInsight.Application.Abstractions;

/// <summary>Lists stored analyses for browsing.</summary>
public interface IAnalysisCatalog
{
    /// <summary>Returns up to <paramref name="take"/> analyses, most recently retrieved first.</summary>
    Task<IReadOnlyList<AnalysisOverview>> ListRecentAsync(int take, CancellationToken cancellationToken = default);
}
