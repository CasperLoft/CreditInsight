using System.Runtime.CompilerServices;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace CreditInsight.Infrastructure.RawData;

/// <summary>
/// Keeps raw provider data in one Azure Blob Storage container (Azurite locally).
/// </summary>
public sealed class AzureBlobRawProviderDataStore(BlobServiceClient blobServiceClient) : IRawProviderDataStore
{
    /// <summary>Also declared in the AppHost, so it is provisioned on deployment.</summary>
    public const string ContainerName = "raw-provider-responses";

    private readonly BlobContainerClient _container = blobServiceClient.GetBlobContainerClient(ContainerName);
    private volatile bool _containerEnsured;

    public async Task UploadAsync(string key, BinaryData content, CancellationToken cancellationToken = default)
    {
        await EnsureContainerAsync(cancellationToken);
        await _container.GetBlobClient(key).UploadAsync(
            content,
            new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" },
                // Write-once: the upload fails instead of replacing an existing blob.
                Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All }
            },
            cancellationToken);
    }

    public async Task<BinaryData?> DownloadAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _container.GetBlobClient(key).DownloadContentAsync(cancellationToken);
            return response.Value.Content;
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return null;
        }
    }

    public Task DeleteIfExistsAsync(string key, CancellationToken cancellationToken = default) =>
        _container.GetBlobClient(key).DeleteIfExistsAsync(cancellationToken: cancellationToken);

    public async IAsyncEnumerable<StoredRawData> ListAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // Nothing has been stored yet in a fresh environment.
        if (!await _container.ExistsAsync(cancellationToken))
        {
            yield break;
        }

        await foreach (var blob in _container.GetBlobsAsync(
                           BlobTraits.None, BlobStates.None, prefix: null, cancellationToken))
        {
            // A blob without a timestamp cannot be aged, so it is never treated as an orphan.
            if ((blob.Properties.CreatedOn ?? blob.Properties.LastModified) is { } createdOn)
            {
                yield return new StoredRawData(blob.Name, createdOn);
            }
        }
    }

    // The AppHost creates the container on deployment; this covers a fresh emulator and other environments.
    private async Task EnsureContainerAsync(CancellationToken cancellationToken)
    {
        if (_containerEnsured)
        {
            return;
        }

        await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        _containerEnsured = true;
    }
}
