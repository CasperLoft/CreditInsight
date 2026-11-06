using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Infrastructure.Persistence;

public sealed class SqlAnalysisInputRepository(CreditInsightDbContext dbContext) : IAnalysisInputRepository
{
    public async Task StoreAsync(AnalysisInput analysisInput, CancellationToken cancellationToken = default)
    {
        try
        {
            await StoreInTransactionAsync(analysisInput, cancellationToken);
        }
        // Database messages can contain server names and statement details, so callers get a generic message.
        catch (Exception exception) when (exception is DbUpdateException or DbException)
        {
            throw new AnalysisInputPersistenceException("The analysis input could not be stored.", exception);
        }
    }

    private async Task StoreInTransactionAsync(AnalysisInput analysisInput, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        dbContext.AnalysisInputs.Add(new AnalysisInputEntity
        {
            AnalysisId = analysisInput.AnalysisId,
            ProviderName = analysisInput.ProviderName,
            ProviderSessionId = analysisInput.ProviderSessionId,
            RawProviderSessionJson = analysisInput.RawProviderSessionJson,
            RetrievedAtUtc = analysisInput.RetrievedAtUtc,
            RawProviderResponsePages = analysisInput.RawProviderResponsePages.Select(page => new RawProviderResponsePageEntity
            {
                AccountId = page.AccountId,
                PageOrder = page.PageOrder,
                RawJson = page.RawJson,
                RetrievedAtUtc = page.RetrievedAtUtc
            }).ToList()
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<AnalysisInput?> GetAsync(Guid analysisId, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.AnalysisInputs
            .AsNoTracking()
            .Include(x => x.RawProviderResponsePages)
            .SingleOrDefaultAsync(x => x.AnalysisId == analysisId, cancellationToken);

        return entity is null
            ? null
            : new AnalysisInput(
                entity.AnalysisId,
                entity.ProviderName,
                entity.ProviderSessionId,
                entity.RawProviderSessionJson,
                entity.RetrievedAtUtc,
                entity.RawProviderResponsePages
                    .OrderBy(page => page.AccountId, StringComparer.Ordinal)
                    .ThenBy(page => page.PageOrder)
                    .Select(page => new RawProviderResponsePage(
                        page.AccountId,
                        page.PageOrder,
                        page.RawJson,
                        page.RetrievedAtUtc))
                    .ToList());
    }
}
