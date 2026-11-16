using Azure;
using CreditInsight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CreditInsight.Infrastructure.RawData;

/// <summary>
/// One cleanup run: deletes raw data blobs older than the grace period that no analysis row points to.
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
        var batch = new List<string>(BatchSize);

        await foreach (var blob in rawData.ListAsync(cancellationToken))
        {
            if (blob.CreatedOn > cutoff)
            {
                continue;
            }

            batch.Add(blob.Key);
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
        IReadOnlyCollection<string> blobKeys,
        CancellationToken cancellationToken)
    {
        var referenced = (await dbContext.AnalysisInputs
                .AsNoTracking()
                .Where(x => blobKeys.Contains(x.RawDataBlobKey))
                .Select(x => x.RawDataBlobKey)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        int deleted = 0, failed = 0;
        foreach (var blobKey in blobKeys.Where(key => !referenced.Contains(key)))
        {
            try
            {
                await rawData.DeleteIfExistsAsync(blobKey, cancellationToken);
                deleted++;
                logger.LogWarning("Deleted orphan raw data blob {BlobKey}: no analysis row points to it.", blobKey);
            }
            catch (RequestFailedException exception)
            {
                // Left for the next run.
                failed++;
                logger.LogError(exception, "Could not delete orphan raw data blob {BlobKey}.", blobKey);
            }
        }

        return new RawDataOrphanCleanupResult(blobKeys.Count, deleted, failed);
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
