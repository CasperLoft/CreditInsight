using Azure;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Infrastructure.Persistence;
using CreditInsight.Infrastructure.RawData;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CreditInsight.Tests;

public sealed class RawDataOrphanCleanerTests : IAsyncLifetime
{
    private static readonly TimeSpan GracePeriod = TimeSpan.FromHours(1);

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly AdjustableTimeProvider _clock = new(new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero));
    private readonly InMemoryRawProviderDataStore _blobs;

    public RawDataOrphanCleanerTests() => _blobs = new InMemoryRawProviderDataStore(_clock);

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _connection.DisposeAsync().AsTask();

    [Fact]
    public async Task CleanUp_DeletesOldBlobsWithoutRowAndKeepsTheRest()
    {
        var stored = await StoreAsync();
        var oldOrphan = await UploadOrphanAsync();
        _clock.Now += GracePeriod + TimeSpan.FromMinutes(1);
        var recentOrphan = await UploadOrphanAsync();

        var result = await CreateCleaner().CleanUpAsync();

        Assert.Equal(new RawDataOrphanCleanupResult(Checked: 2, Deleted: 1, Failed: 0), result);
        Assert.DoesNotContain(oldOrphan, _blobs.Blobs.Keys);
        Assert.Contains(RawDataBlobKey.For(stored), _blobs.Blobs.Keys);
        Assert.Contains(recentOrphan, _blobs.Blobs.Keys);
    }

    [Fact]
    public async Task CleanUp_KeepsAnOrphanInsideTheGracePeriod()
    {
        // It may still be waiting for its row.
        var inFlight = await UploadOrphanAsync();
        _clock.Now += GracePeriod - TimeSpan.FromSeconds(1);

        var result = await CreateCleaner().CleanUpAsync();

        Assert.Equal(0, result.Checked);
        Assert.Contains(inFlight, _blobs.Blobs.Keys);
    }

    [Fact]
    public async Task CleanUp_WhenADeleteFails_ReportsItAndKeepsTheBlobForTheNextRun()
    {
        var orphan = await UploadOrphanAsync();
        _clock.Now += GracePeriod * 2;
        _blobs.DeleteFailure = new RequestFailedException(503, "unavailable");

        var result = await CreateCleaner().CleanUpAsync();

        Assert.Equal(new RawDataOrphanCleanupResult(Checked: 1, Deleted: 0, Failed: 1), result);
        Assert.Contains(orphan, _blobs.Blobs.Keys);
    }

    [Fact]
    public async Task CleanUp_LeavesBlobsItDidNotNameAlone()
    {
        await _blobs.UploadAsync("notes.json", BinaryData.FromString("{}"));
        await _blobs.UploadAsync(RawDataBlobKey.For(Guid.NewGuid()).ToUpperInvariant(), BinaryData.FromString("{}"));
        _clock.Now += GracePeriod * 2;

        var result = await CreateCleaner().CleanUpAsync();

        Assert.Equal(0, result.Checked);
        Assert.Equal(2, _blobs.Blobs.Count);
    }

    [Fact]
    public async Task CleanUp_RemovesTheBlobOfAFailedSqlWriteWhoseImmediateDeleteAlsoFailed()
    {
        // The case the repository cannot handle alone: the row fails, and so does deleting the blob.
        var input = new AnalysisInput(Guid.NewGuid(), "Enable Banking", null, "{}", _clock.GetUtcNow(), []);
        _blobs.DeleteFailure = new RequestFailedException(503, "unavailable");
        await using (var failingContext = CreateContext(new FailingSaveChangesInterceptor()))
        {
            await Assert.ThrowsAsync<AnalysisInputPersistenceException>(() =>
                CreateRepository(failingContext).StoreAsync(input));
        }
        Assert.Single(_blobs.Blobs);

        _blobs.DeleteFailure = null;
        _clock.Now += GracePeriod * 2;
        await CreateCleaner().CleanUpAsync();

        Assert.Empty(_blobs.Blobs);
    }

    [Fact]
    public async Task CleanUp_ChecksBlobsInBatches()
    {
        // More than one batch of 100, with a referenced blob among them.
        var stored = await StoreAsync();
        for (var i = 0; i < 250; i++)
        {
            await UploadOrphanAsync();
        }
        _clock.Now += GracePeriod * 2;

        var result = await CreateCleaner().CleanUpAsync();

        Assert.Equal(new RawDataOrphanCleanupResult(Checked: 251, Deleted: 250, Failed: 0), result);
        Assert.Equal(RawDataBlobKey.For(stored), Assert.Single(_blobs.Blobs.Keys));
    }

    private async Task<Guid> StoreAsync()
    {
        var analysisId = Guid.NewGuid();
        await using var context = CreateContext();
        await CreateRepository(context).StoreAsync(
            new AnalysisInput(analysisId, "Enable Banking", null, "{}", _clock.GetUtcNow(), []));
        return analysisId;
    }

    private async Task<string> UploadOrphanAsync()
    {
        var blobKey = RawDataBlobKey.For(Guid.NewGuid());
        await _blobs.UploadAsync(blobKey, BinaryData.FromString("{}"));
        return blobKey;
    }

    private RawDataOrphanCleaner CreateCleaner() => new(
        _blobs,
        CreateContext(),
        Options.Create(new RawDataOrphanCleanupOptions { GracePeriod = GracePeriod }),
        _clock,
        NullLogger<RawDataOrphanCleaner>.Instance);

    private BlobBackedAnalysisInputRepository CreateRepository(CreditInsightDbContext context) =>
        new(context, _blobs, NullLogger<BlobBackedAnalysisInputRepository>.Instance);

    private CreditInsightDbContext CreateContext(params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<CreditInsightDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(interceptors)
            .Options);

    private sealed class FailingSaveChangesInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default) =>
            throw new DbUpdateException("Server=db-host;Password=secret");
    }
}
