using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Infrastructure.Persistence;

/// <summary>
/// Lists analyses from their input rows, with the result status and transaction count of each. Ordering happens in
/// memory because SQLite cannot order by <see cref="DateTimeOffset"/>; that is acceptable while the list only serves
/// local development.
/// </summary>
public sealed class SqlAnalysisCatalog(CreditInsightDbContext dbContext) : IAnalysisCatalog
{
    public async Task<IReadOnlyList<AnalysisOverview>> ListRecentAsync(int take, CancellationToken cancellationToken = default)
    {
        var overviews = await dbContext.AnalysisInputs
            .AsNoTracking()
            .Select(input => new AnalysisOverview(
                input.AnalysisId,
                input.ProviderName,
                input.AccountHolderName,
                input.RetrievedAtUtc,
                dbContext.Transactions.Count(transaction => transaction.AnalysisId == input.AnalysisId),
                dbContext.AnalysisResults
                    .Where(result => result.AnalysisId == input.AnalysisId)
                    .Select(result => (AnalysisStatus?)result.Status)
                    .FirstOrDefault(),
                dbContext.AnalysisResults
                    .Where(result => result.AnalysisId == input.AnalysisId)
                    .Select(result => (DateTimeOffset?)result.AnalysedAtUtc)
                    .FirstOrDefault()))
            .ToListAsync(cancellationToken);

        return overviews
            .OrderByDescending(overview => overview.RetrievedAtUtc)
            .ThenBy(overview => overview.AnalysisId)
            .Take(take)
            .ToList();
    }
}
