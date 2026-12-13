using CreditInsight.Application.Analysis;
using CreditInsight.Application.Transactions;
using CreditInsight.Infrastructure.Persistence;
using CreditInsight.Infrastructure.RawData;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Tests;

public sealed class SqlAnalysisCatalogTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private DbContextOptions<CreditInsightDbContext> _options = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _options = new DbContextOptionsBuilder<CreditInsightDbContext>().UseSqlite(_connection).Options;
        await using var context = new CreditInsightDbContext(_options);
        await context.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _connection.DisposeAsync().AsTask();

    [Fact]
    public async Task ListRecent_ReturnsNewestFirstWithStatusAndTransactionCount()
    {
        var oldest = await StoreInputAsync(DateTimeOffset.UnixEpoch);
        var newest = await StoreInputAsync(DateTimeOffset.UnixEpoch.AddDays(2), "Sofie Nielsen");
        var middle = await StoreInputAsync(DateTimeOffset.UnixEpoch.AddDays(1));
        var analysedAt = DateTimeOffset.UnixEpoch.AddDays(3);

        await using (var context = new CreditInsightDbContext(_options))
        {
            await new SqlTransactionRepository(context).StoreAsync(newest, [Transaction(0), Transaction(1)]);
            await new SqlAnalysisResultRepository(context).StoreAsync(
                new TransactionAnalysisResult(newest, AnalysisStatus.InsufficientData, new AnalysisSummary(2, [], null), []),
                analysedAt);
        }

        await using var read = new CreditInsightDbContext(_options);
        var listed = await new SqlAnalysisCatalog(read).ListRecentAsync(10);

        Assert.Equal([newest, middle, oldest], listed.Select(x => x.AnalysisId));
        Assert.Equal(("Enable Banking", "Sofie Nielsen", 2, AnalysisStatus.InsufficientData, analysedAt),
            (listed[0].ProviderName, listed[0].AccountHolderName, listed[0].TransactionCount, listed[0].Status!.Value,
                listed[0].AnalysedAtUtc!.Value));
        Assert.Equal(((string?)null, 0, (AnalysisStatus?)null, (DateTimeOffset?)null),
            (listed[1].AccountHolderName, listed[1].TransactionCount, listed[1].Status, listed[1].AnalysedAtUtc));
    }

    [Fact]
    public async Task ListRecent_ReturnsAtMostTake()
    {
        await StoreInputAsync(DateTimeOffset.UnixEpoch);
        var newest = await StoreInputAsync(DateTimeOffset.UnixEpoch.AddDays(1));
        await using var context = new CreditInsightDbContext(_options);

        var listed = await new SqlAnalysisCatalog(context).ListRecentAsync(1);

        Assert.Equal(newest, Assert.Single(listed).AnalysisId);
    }

    private static Transaction Transaction(int index) => new(
        Guid.NewGuid(), "account-1", null, 100, "DKK", TransactionDirection.Debit,
        null, null, null, null, [], null, new TransactionProvenance("account-1", 0, index));

    private async Task<Guid> StoreInputAsync(DateTimeOffset retrievedAtUtc, string? accountHolderName = null)
    {
        var analysisId = Guid.NewGuid();
        await using var context = new CreditInsightDbContext(_options);
        context.AnalysisInputs.Add(new AnalysisInputEntity
        {
            AnalysisId = analysisId,
            ProviderName = "Enable Banking",
            AccountHolderName = accountHolderName,
            RetrievedAtUtc = retrievedAtUtc,
            RawDataSha256 = new byte[RawDataHash.Length]
        });
        await context.SaveChangesAsync();
        return analysisId;
    }
}
