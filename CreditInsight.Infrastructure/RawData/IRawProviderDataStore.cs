namespace CreditInsight.Infrastructure.RawData;

/// <summary>
/// Write-once storage for the raw provider data of an analysis: one document per analysis, addressed by key.
/// </summary>
/// <remarks>Failures surface as <see cref="Azure.RequestFailedException"/>.</remarks>
public interface IRawProviderDataStore
{
    /// <summary>Writes a new document. Fails with status 409 if <paramref name="key"/> already exists, so a stored
    /// document is never overwritten.</summary>
    Task UploadAsync(string key, BinaryData content, CancellationToken cancellationToken = default);

    /// <returns>The document, or null if <paramref name="key"/> does not exist.</returns>
    Task<BinaryData?> DownloadAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Removes a document that has no analysis row, after the row could not be written.</summary>
    Task DeleteIfExistsAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Lists every stored document, for orphan cleanup.</summary>
    IAsyncEnumerable<StoredRawData> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>A stored raw data document and when it was written.</summary>
public sealed record StoredRawData(string Key, DateTimeOffset CreatedOn);
