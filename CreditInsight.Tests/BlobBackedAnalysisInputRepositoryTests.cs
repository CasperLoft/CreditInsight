using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Azure;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Infrastructure.Persistence;
using CreditInsight.Infrastructure.RawData;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace CreditInsight.Tests;

public sealed class BlobBackedAnalysisInputRepositoryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset RetrievedAtUtc = new(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly InMemoryRawProviderDataStore _blobs = new();

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _connection.DisposeAsync().AsTask();

    [Fact]
    public async Task StoreAndGet_KeepsRawDataOnlyInTheBlobInRetrievalOrder()
    {
        var input = CreateInput(Guid.NewGuid(),
        [
            new RawProviderResponsePage("account-b", 0, "{\"page\":1}", RetrievedAtUtc),
            new RawProviderResponsePage("account-b", 1, "{\"page\":2}", RetrievedAtUtc.AddMilliseconds(5)),
            new RawProviderResponsePage("account-a", 0, "{\"page\":1}", RetrievedAtUtc.AddMilliseconds(9))
        ]);
        await using var context = CreateContext();

        await CreateRepository(context).StoreAsync(input);
        var stored = await CreateRepository(CreateContext()).GetAsync(input.AnalysisId);

        // One row and one blob, named after the analysis ID.
        Assert.Equal(RawDataBlobKey.For(input.AnalysisId), Assert.Single(_blobs.Blobs.Keys));
        var row = await CreateContext().AnalysisInputs.SingleAsync();
        Assert.Equal((input.AnalysisId, "Sofie Nielsen"), (row.AnalysisId, row.AccountHolderName));

        Assert.NotNull(stored);
        Assert.Equal(input.AnalysisId, stored.AnalysisId);
        Assert.Equal(input.ProviderName, stored.ProviderName);
        Assert.Equal(input.ProviderSessionId, stored.ProviderSessionId);
        Assert.Equal(input.RawProviderSessionJson, stored.RawProviderSessionJson);
        Assert.Equal(input.RetrievedAtUtc, stored.RetrievedAtUtc);
        // Account and page order are kept as retrieved, not sorted.
        Assert.Equal(input.RawProviderResponsePages, stored.RawProviderResponsePages);
    }

    [Fact]
    public async Task Store_KeepsEveryProviderResponseByteForByte()
    {
        // Whitespace, key order, escapes and number formats that a re-serialization would change.
        const string session = "{\"session_id\" : \"s-1\",\n  \"accounts\": [ {\"uid\":\"acc-1\"} ],\"extra\":1.50}";
        const string firstPage = "{ \"transactions\": [ {\"amount\":\"100.50\",\"text\":\"K\\u00f8b \\/ betaling\",\"n\":1E2} ],\n\t\"continuation_key\":\"next\" }";
        const string secondPage = "{\"z\":1,\"a\":2,\"transactions\":[],\"emoji\":\"æøå 😀\"}";
        var provider = new ScriptedEnableBankingClient(session, firstPage, secondPage);
        await using var context = CreateContext();
        var collector = new OpenBankingCallbackProcessor(provider, CreateRepository(context), TimeProvider.System);
        var analysisId = Guid.NewGuid();

        await collector.CollectAsync(analysisId, "code", transactionLookbackDays: 90);

        var blob = _blobs.Blobs[RawDataBlobKey.For(analysisId)].ToArray();
        // The exact UTF-8 bytes of each response appear in the blob, not a re-encoded version.
        foreach (var response in new[] { session, firstPage, secondPage })
        {
            Assert.True(Contains(blob, Encoding.UTF8.GetBytes(response)), $"Blob does not contain {response}");
        }

        using var document = JsonDocument.Parse(blob);
        Assert.Equal(session, document.RootElement.GetProperty("session").GetProperty("response").GetRawText());
        var account = Assert.Single(document.RootElement.GetProperty("accounts").EnumerateArray());
        Assert.Equal("acc-1", account.GetProperty("accountId").GetString());
        Assert.Equal(
            [firstPage, secondPage],
            account.GetProperty("pages").EnumerateArray().Select(page => page.GetProperty("response").GetRawText()));
    }

    [Fact]
    public async Task Store_WhenSqlWriteFails_DeletesTheBlobAndHidesDatabaseDetails()
    {
        var input = CreateInput(Guid.NewGuid(), [new RawProviderResponsePage("account-a", 0, "{}", RetrievedAtUtc)]);
        await using var context = CreateContext(new FailingSaveChangesInterceptor());

        var exception = await Assert.ThrowsAsync<AnalysisInputPersistenceException>(() =>
            CreateRepository(context).StoreAsync(input));

        Assert.Equal("The analysis input could not be stored.", exception.Message);
        Assert.Equal(1, _blobs.UploadCount);
        Assert.Empty(_blobs.Blobs);
        Assert.Empty(await CreateContext().AnalysisInputs.ToListAsync());
    }

    [Fact]
    public async Task Store_WhenBlobAlreadyExists_FailsWithoutOverwritingOrDeletingIt()
    {
        var analysisId = Guid.NewGuid();
        await CreateRepository(CreateContext()).StoreAsync(
            CreateInput(analysisId, [new RawProviderResponsePage("account-a", 0, "{\"original\":true}", RetrievedAtUtc)]));
        var original = _blobs.Blobs.Single().Value.ToString();

        await Assert.ThrowsAsync<AnalysisInputPersistenceException>(() =>
            CreateRepository(CreateContext()).StoreAsync(
                CreateInput(analysisId, [new RawProviderResponsePage("account-a", 0, "{\"replacement\":true}", RetrievedAtUtc)])));

        Assert.Equal(original, _blobs.Blobs.Single().Value.ToString());
        Assert.Single(await CreateContext().AnalysisInputs.ToListAsync());
    }

    [Fact]
    public async Task Store_WhenBlobUploadFails_WritesNoRow()
    {
        _blobs.UploadFailure = new RequestFailedException(503, "account=secret-account");

        var exception = await Assert.ThrowsAsync<AnalysisInputPersistenceException>(() =>
            CreateRepository(CreateContext()).StoreAsync(CreateInput(Guid.NewGuid(), [])));

        Assert.DoesNotContain("secret-account", exception.Message);
        Assert.Empty(await CreateContext().AnalysisInputs.ToListAsync());
    }

    [Fact]
    public async Task Get_ReturnsNullForUnknownAnalysis() =>
        Assert.Null(await CreateRepository(CreateContext()).GetAsync(Guid.NewGuid()));

    [Fact]
    public async Task Get_WhenBlobIsMissing_ThrowsPersistenceException()
    {
        var input = CreateInput(Guid.NewGuid(), []);
        await CreateRepository(CreateContext()).StoreAsync(input);
        _blobs.Blobs.Clear();

        await Assert.ThrowsAsync<AnalysisInputPersistenceException>(() =>
            CreateRepository(CreateContext()).GetAsync(input.AnalysisId));
    }

    [Fact]
    public async Task Store_KeepsTheSha256OfTheUploadedBlobWithTheRow()
    {
        var input = CreateInput(Guid.NewGuid(), [new RawProviderResponsePage("account-a", 0, "{}", RetrievedAtUtc)]);

        await CreateRepository(CreateContext()).StoreAsync(input);

        var row = await CreateContext().AnalysisInputs.SingleAsync();
        var blob = _blobs.Blobs[RawDataBlobKey.For(input.AnalysisId)].ToArray();
        Assert.Equal(SHA256.HashData(blob), row.RawDataSha256);
    }

    [Fact]
    public async Task Get_WhenBlobWasChangedAfterStoring_ThrowsInsteadOfReturningIt()
    {
        var input = CreateInput(Guid.NewGuid(), [new RawProviderResponsePage("account-a", 0, "{\"amount\":\"100.00\"}", RetrievedAtUtc)]);
        await CreateRepository(CreateContext()).StoreAsync(input);
        var key = RawDataBlobKey.For(input.AnalysisId);
        // Still a valid document for the same analysis, so only the hash can tell.
        _blobs.Blobs[key] = BinaryData.FromString(_blobs.Blobs[key].ToString().Replace("100.00", "999.00"));

        var exception = await Assert.ThrowsAsync<AnalysisInputPersistenceException>(() =>
            CreateRepository(CreateContext()).GetAsync(input.AnalysisId));

        Assert.Contains("changed after it was stored", exception.Message);
    }

    [Fact]
    public async Task Get_WhenBlobWasReplacedByAnotherAnalysisBlob_ThrowsInsteadOfReturningIt()
    {
        var first = CreateInput(Guid.NewGuid(), [new RawProviderResponsePage("account-a", 0, "{\"n\":1}", RetrievedAtUtc)]);
        var second = CreateInput(Guid.NewGuid(), [new RawProviderResponsePage("account-a", 0, "{\"n\":2}", RetrievedAtUtc)]);
        await CreateRepository(CreateContext()).StoreAsync(first);
        await CreateRepository(CreateContext()).StoreAsync(second);
        _blobs.Blobs[RawDataBlobKey.For(first.AnalysisId)] = _blobs.Blobs[RawDataBlobKey.For(second.AnalysisId)];

        await Assert.ThrowsAsync<AnalysisInputPersistenceException>(() =>
            CreateRepository(CreateContext()).GetAsync(first.AnalysisId));
    }

    [Fact]
    public async Task Delete_RemovesTheRowResultTransactionsAndBlob()
    {
        var input = CreateInput(Guid.NewGuid(), [new RawProviderResponsePage("account-a", 0, "{}", RetrievedAtUtc)]);
        var other = CreateInput(Guid.NewGuid(), []);
        await CreateRepository(CreateContext()).StoreAsync(input);
        await CreateRepository(CreateContext()).StoreAsync(other);
        await using (var context = CreateContext())
        {
            await new SqlTransactionRepository(context).StoreAsync(input.AnalysisId,
            [
                new CreditInsight.Application.Transactions.Transaction(Guid.NewGuid(), "account-a", null, 100, "DKK",
                    CreditInsight.Application.Transactions.TransactionDirection.Debit, null, null, null, null, [], null,
                    new CreditInsight.Application.Transactions.TransactionProvenance("account-a", 0, 0))
            ]);
            await new SqlAnalysisResultRepository(context).StoreAsync(new CreditInsight.Application.Analysis.TransactionAnalysisResult(
                input.AnalysisId, CreditInsight.Application.Analysis.AnalysisStatus.Completed,
                new CreditInsight.Application.Analysis.AnalysisSummary(1, [], null), []), RetrievedAtUtc);
        }

        Assert.True(await CreateRepository(CreateContext()).DeleteAsync(input.AnalysisId));

        await using var read = CreateContext();
        Assert.Equal(other.AnalysisId, (await read.AnalysisInputs.SingleAsync()).AnalysisId);
        Assert.Empty(await read.Transactions.ToListAsync());
        Assert.Empty(await read.AnalysisResults.ToListAsync());
        Assert.Equal(RawDataBlobKey.For(other.AnalysisId), Assert.Single(_blobs.Blobs.Keys));
    }

    [Fact]
    public async Task Delete_UnknownAnalysisReturnsFalseAndKeepsBlobs()
    {
        var input = CreateInput(Guid.NewGuid(), []);
        await CreateRepository(CreateContext()).StoreAsync(input);

        Assert.False(await CreateRepository(CreateContext()).DeleteAsync(Guid.NewGuid()));
        Assert.Single(_blobs.Blobs);
    }

    [Fact]
    public async Task Delete_WhenTheBlobCannotBeDeleted_RemovesTheRowAndReportsFailure()
    {
        var input = CreateInput(Guid.NewGuid(), []);
        await CreateRepository(CreateContext()).StoreAsync(input);
        _blobs.DeleteFailure = new RequestFailedException(500, "storage account secret-content");

        var exception = await Assert.ThrowsAsync<AnalysisInputPersistenceException>(() =>
            CreateRepository(CreateContext()).DeleteAsync(input.AnalysisId));

        Assert.DoesNotContain("secret-content", exception.Message);
        Assert.Empty(await CreateContext().AnalysisInputs.ToListAsync());
    }

    private CreditInsightDbContext CreateContext(params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<CreditInsightDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(interceptors)
            .Options);

    private BlobBackedAnalysisInputRepository CreateRepository(CreditInsightDbContext context) =>
        new(context, _blobs, NullLogger<BlobBackedAnalysisInputRepository>.Instance);

    private static AnalysisInput CreateInput(Guid analysisId, IReadOnlyList<RawProviderResponsePage> pages) => new(
        analysisId,
        "Enable Banking",
        "provider-session-1",
        "{\"session_id\":\"provider-session-1\",\"accounts\":[{\"uid\":\"account-a\",\"name\":\"Sofie Nielsen\"}]}",
        RetrievedAtUtc,
        pages);

    private static bool Contains(byte[] haystack, byte[] needle) =>
        haystack.AsSpan().IndexOf(needle) >= 0;

    private sealed class FailingSaveChangesInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default) =>
            throw new DbUpdateException("Server=db-host;Password=secret");
    }

    /// <summary>One account with two pages linked by a continuation key, parsed the way the real client does.</summary>
    private sealed class ScriptedEnableBankingClient(string session, string firstPage, string secondPage)
        : IEnableBankingApiClient
    {
        public Task<JsonElement> GetApplicationAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Uri> StartAuthorizationAsync(string country, string aspspName, string state, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<JsonElement> CreateSessionAsync(string authorizationCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(Parse(session));

        public Task<JsonElement> GetTransactionsAsync(string accountId, DateOnly dateFrom, DateOnly dateTo, string? continuationKey = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Parse(continuationKey is null ? firstPage : secondPage));

        private static JsonElement Parse(string json)
        {
            using var document = JsonDocument.Parse(Encoding.UTF8.GetBytes(json));
            return document.RootElement.Clone();
        }
    }
}
