using System.Runtime.CompilerServices;
using Azure;
using CreditInsight.Infrastructure.RawData;

namespace CreditInsight.Tests;

/// <summary>Stands in for blob storage, with the same write-once and failure behaviour as the Azure store.</summary>
public sealed class InMemoryRawProviderDataStore(TimeProvider? clock = null) : IRawProviderDataStore
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public Dictionary<string, BinaryData> Blobs { get; } = [];
    public Dictionary<string, DateTimeOffset> CreatedOn { get; } = [];
    public RequestFailedException? UploadFailure { get; set; }
    public RequestFailedException? DeleteFailure { get; set; }
    public int UploadCount { get; private set; }

    public Task UploadAsync(string key, BinaryData content, CancellationToken cancellationToken = default)
    {
        if (UploadFailure is not null)
        {
            return Task.FromException(UploadFailure);
        }

        // Mirrors the If-None-Match: * condition of the real store.
        if (!Blobs.TryAdd(key, BinaryData.FromBytes(content.ToArray())))
        {
            return Task.FromException(new RequestFailedException(409, "BlobAlreadyExists"));
        }

        CreatedOn[key] = _clock.GetUtcNow();
        UploadCount++;
        return Task.CompletedTask;
    }

    public Task<BinaryData?> DownloadAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Blobs.GetValueOrDefault(key));

    public Task DeleteIfExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        if (DeleteFailure is not null)
        {
            return Task.FromException(DeleteFailure);
        }

        Blobs.Remove(key);
        CreatedOn.Remove(key);
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<StoredRawData> ListAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // A snapshot, so callers can delete while listing, as they can with blob storage.
        foreach (var (key, createdOn) in CreatedOn.ToList())
        {
            await Task.Yield();
            yield return new StoredRawData(key, createdOn);
        }
    }
}

/// <summary>A clock tests can move forward.</summary>
public sealed class AdjustableTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
