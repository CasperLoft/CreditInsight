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
/// Stores the raw provider data of an analysis as one write-once blob, and the analysis row in SQL. The blob is the
/// only copy of the raw data; its name is derived from the analysis ID (<see cref="RawDataBlobKey"/>).
/// </summary>
/// <remarks>
/// <para>The two stores share no transaction, so the blob is written first: a row then never points to a missing blob.
/// If the row cannot be written, the blob is deleted again.</para>
/// <para>The row keeps the blob's SHA-256 (<see cref="RawDataHash"/>), and every read checks it, so raw data changed
/// in blob storage after it was stored is never returned.</para>
/// </remarks>
public sealed class BlobBackedAnalysisInputRepository(
    CreditInsightDbContext dbContext,
    IRawProviderDataStore rawData,
    ILogger<BlobBackedAnalysisInputRepository> logger) : IAnalysisInputRepository
{
    private const string StoreFailed = "The analysis input could not be stored.";
    private const string ReadFailed = "The analysis input could not be read.";
    private const string DeleteFailed = "The analysis could not be deleted.";

    public async Task StoreAsync(AnalysisInput analysisInput, CancellationToken cancellationToken = default)
    {
        var blobKey = RawDataBlobKey.For(analysisInput.AnalysisId);
        var content = RawAnalysisInputDocument.Serialize(analysisInput);

        // Storage messages can contain account names and request details, so callers get a generic message.
        try
        {
            await rawData.UploadAsync(blobKey, content, cancellationToken);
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
                AccountHolderName = AccountHolderName.FromSession(analysisInput.RawProviderSessionJson),
                RetrievedAtUtc = analysisInput.RetrievedAtUtc,
                // Hashed from the bytes that were uploaded, not re-serialized, so it matches the blob exactly.
                RawDataSha256 = RawDataHash.Compute(content)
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
            // The row is what makes an analysis exist; a blob without one is an orphan awaiting cleanup.
            var expectedHash = await dbContext.AnalysisInputs
                .Where(x => x.AnalysisId == analysisId)
                .Select(x => x.RawDataSha256)
                .SingleOrDefaultAsync(cancellationToken);
            if (expectedHash is null)
            {
                return null;
            }

            var blobKey = RawDataBlobKey.For(analysisId);
            var content = await rawData.DownloadAsync(blobKey, cancellationToken)
                ?? throw new AnalysisInputPersistenceException($"{ReadFailed} Its raw data blob is missing.");
            if (!RawDataHash.Matches(content, expectedHash))
            {
                logger.LogError(
                    "Raw data blob {BlobKey} does not match the SHA-256 stored for analysis {AnalysisId}; it was changed after it was stored.",
                    blobKey,
                    analysisId);
                throw new AnalysisInputPersistenceException($"{ReadFailed} Its raw data was changed after it was stored.");
            }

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

    /// <remarks>
    /// The row goes first, so a row never points to a missing blob; the database cascades it to the result and the
    /// transactions. If the blob then cannot be deleted, the caller is told, and orphan cleanup removes it later.
    /// </remarks>
    public async Task<bool> DeleteAsync(Guid analysisId, CancellationToken cancellationToken = default)
    {
        int deletedRows;
        try
        {
            deletedRows = await dbContext.AnalysisInputs
                .Where(x => x.AnalysisId == analysisId)
                .ExecuteDeleteAsync(cancellationToken);
        }
        catch (DbException exception)
        {
            throw new AnalysisInputPersistenceException(DeleteFailed, exception);
        }

        if (deletedRows == 0)
        {
            return false;
        }

        var blobKey = RawDataBlobKey.For(analysisId);
        try
        {
            await rawData.DeleteIfExistsAsync(blobKey, CancellationToken.None);
        }
        catch (RequestFailedException exception)
        {
            logger.LogError(
                exception,
                "Deleted analysis {AnalysisId}, but its raw data blob {BlobKey} could not be deleted; orphan cleanup must remove it.",
                analysisId,
                blobKey);
            throw new AnalysisInputPersistenceException($"{DeleteFailed} Its raw data is removed by a later cleanup.", exception);
        }

        logger.LogInformation("Deleted analysis {AnalysisId} and its raw data blob.", analysisId);
        return true;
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
