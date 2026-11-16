using System.Data.Common;
using System.Text.Json;
using Azure;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Infrastructure.RawData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CreditInsight.Infrastructure.Persistence;

/// <summary>
/// Stores the raw provider data of an analysis as one write-once blob, and the analysis row in SQL with the blob
/// key. The blob is the only copy of the raw data.
/// </summary>
/// <remarks>
/// The two stores share no transaction, so the blob is written first: a row then never points to a missing blob.
/// If the row cannot be written, the blob is deleted again.
/// </remarks>
public sealed class BlobBackedAnalysisInputRepository(
    CreditInsightDbContext dbContext,
    IRawProviderDataStore rawData,
    ILogger<BlobBackedAnalysisInputRepository> logger) : IAnalysisInputRepository
{
    private const string StoreFailed = "The analysis input could not be stored.";
    private const string ReadFailed = "The analysis input could not be read.";

    public static string GetBlobKey(Guid analysisId) => $"{analysisId:D}.json";

    public async Task StoreAsync(AnalysisInput analysisInput, CancellationToken cancellationToken = default)
    {
        var blobKey = GetBlobKey(analysisInput.AnalysisId);

        // Storage messages can contain account names and request details, so callers get a generic message.
        try
        {
            await rawData.UploadAsync(blobKey, RawAnalysisInputDocument.Serialize(analysisInput), cancellationToken);
        }
        catch (RequestFailedException exception)
        {
            // Includes 409 for an existing blob, which belongs to another row and must not be deleted here.
            throw new AnalysisInputPersistenceException(StoreFailed, exception);
        }

        try
        {
            dbContext.AnalysisInputs.Add(new AnalysisInputEntity
            {
                AnalysisId = analysisInput.AnalysisId,
                ProviderName = analysisInput.ProviderName,
                ProviderSessionId = analysisInput.ProviderSessionId,
                RetrievedAtUtc = analysisInput.RetrievedAtUtc,
                RawDataBlobKey = blobKey
            });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            // Covers cancellation too: without its row the blob would be an orphan.
            await DeleteOrphanAsync(blobKey);
            if (exception is DbUpdateException or DbException)
            {
                throw new AnalysisInputPersistenceException(StoreFailed, exception);
            }

            throw;
        }
    }

    public async Task<AnalysisInput?> GetAsync(Guid analysisId, CancellationToken cancellationToken = default)
    {
        try
        {
            var blobKey = await dbContext.AnalysisInputs
                .AsNoTracking()
                .Where(x => x.AnalysisId == analysisId)
                .Select(x => x.RawDataBlobKey)
                .SingleOrDefaultAsync(cancellationToken);
            if (blobKey is null)
            {
                return null;
            }

            var content = await rawData.DownloadAsync(blobKey, cancellationToken)
                ?? throw new AnalysisInputPersistenceException($"{ReadFailed} Its raw data blob is missing.");
            var input = RawAnalysisInputDocument.Deserialize(content);

            return input.AnalysisId == analysisId
                ? input
                : throw new AnalysisInputPersistenceException($"{ReadFailed} Its raw data blob belongs to another analysis.");
        }
        catch (Exception exception) when (exception is DbException or RequestFailedException or JsonException or InvalidDataException)
        {
            throw new AnalysisInputPersistenceException(ReadFailed, exception);
        }
    }

    private async Task DeleteOrphanAsync(string blobKey)
    {
        try
        {
            // Not cancellable: the caller's token may be the reason the row was not written.
            await rawData.DeleteIfExistsAsync(blobKey, CancellationToken.None);
            logger.LogWarning("Deleted raw data blob {BlobKey} because its analysis row could not be stored.", blobKey);
        }
        catch (RequestFailedException exception)
        {
            logger.LogError(
                exception,
                "Raw data blob {BlobKey} has no analysis row and could not be deleted; orphan cleanup must remove it.",
                blobKey);
        }
    }
}
