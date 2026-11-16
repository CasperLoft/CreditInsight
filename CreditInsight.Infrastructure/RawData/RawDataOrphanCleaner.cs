using Azure;
using CreditInsight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CreditInsight.Infrastructure.RawData;

/// <summary>
/// One cleanup run: deletes raw data blobs older than the grace period whose analysis has no row.
/// </summary>
/// <remarks>
/// The input repository already deletes the blob when the row cannot be written. This covers the case it cannot:
/// the process stopping between the two writes.
/// </remarks>
public sealed class RawDataOrphanCleaner(
    IRawProviderDataStore rawData,
    CreditInsightDbContext dbContext,
    IOptions<RawDataOrphanCleanupOptions> options,
    TimeProvider clock,
    ILogger<RawDataOrphanCleaner> logger)
{
    private const int BatchSize = 100;

    public async Task<RawDataOrphanCleanupResult> CleanUpAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = clock.GetUtcNow() - options.Value.GracePeriod;
        var result = new RawDataOrphanCleanupResult(0, 0, 0);
        var batch = new List<Guid>(BatchSize);

        await foreach (var blob in rawData.ListAsync(cancellationToken))
        {
            if (blob.CreatedOn > cutoff)
            {
                continue;
            }

            if (!RawDataBlobKey.TryGetAnalysisId(blob.Key, out var analysisId))
            {
                // Not named by this application, so not ours to judge.
                logger.LogWarning("Skipped raw data blob {BlobKey}: its name is not an analysis ID.", blob.Key);
                continue;
            }

            batch.Add(analysisId);
            if (batch.Count == BatchSize)
            {
                result += await CleanUpBatchAsync(batch, cancellationToken);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            result += await CleanUpBatchAsync(batch, cancellationToken);
        }

        return result;
    }

    private async Task<RawDataOrphanCleanupResult> CleanUpBatchAsync(
        IReadOnlyCollection<Guid> analysisIds,
        CancellationToken cancellationToken)
    {
        var existing = (await dbContext.AnalysisInputs
                .AsNoTracking()
                .Where(x => analysisIds.Contains(x.AnalysisId))
                .Select(x => x.AnalysisId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        int deleted = 0, failed = 0;
        foreach (var analysisId in analysisIds.Where(id => !existing.Contains(id)))
        {
            var blobKey = RawDataBlobKey.For(analysisId);
            try
            {
                await rawData.DeleteIfExistsAsync(blobKey, cancellationToken);
                deleted++;
                logger.LogWarning("Deleted orphan raw data blob {BlobKey}: analysis {AnalysisId} has no row.", blobKey, analysisId);
            }
            catch (RequestFailedException exception)
            {
                // Left for the next run.
                failed++;
                logger.LogError(exception, "Could not delete orphan raw data blob {BlobKey}.", blobKey);
            }
        }

        return new RawDataOrphanCleanupResult(analysisIds.Count, deleted, failed);
    }
}

/// <param name="Checked">Blobs old enough to be checked against the analysis rows.</param>
/// <param name="Deleted">Orphans deleted.</param>
/// <param name="Failed">Orphans that could not be deleted and are retried on the next run.</param>
public sealed record RawDataOrphanCleanupResult(int Checked, int Deleted, int Failed)
{
    public static RawDataOrphanCleanupResult operator +(RawDataOrphanCleanupResult left, RawDataOrphanCleanupResult right) =>
        new(left.Checked + right.Checked, left.Deleted + right.Deleted, left.Failed + right.Failed);
}
