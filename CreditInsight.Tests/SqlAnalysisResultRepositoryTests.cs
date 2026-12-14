using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Infrastructure.Persistence;
using CreditInsight.Infrastructure.RawData;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Tests;

public sealed class SqlAnalysisResultRepositoryTests : IAsyncLifetime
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
    public async Task StoreAndGet_PreservesResultFlagsReferencesAndOrdering()
    {
        var analysisId = await StoreInputAsync();
        var result = new TransactionAnalysisResult(
            analysisId,
            AnalysisStatus.Completed,
            new AnalysisSummary(
                3,
                [
                    new CurrencyTotal("NOK", 150_000, 4_250, 145_750, new CurrencyBudget(150_000, 4_000, 250, 146_000, 145_750)),
                    new CurrencyTotal("DKK", 0, 100, -100)
                ],
                new AnalysisPeriod(new DateOnly(2026, 9, 1), new DateOnly(2026, 11, 30))),
            [
                new AnalysisFlag("SECOND_RULE", "Explained.", "Because.", FlagSeverity.High, []),
                new AnalysisFlag(
                    "POSSIBLE_ACCOUNT_TRANSFER",
                    "Possible transfer.",
                    "Remittance matched.",
                    FlagSeverity.Unknown,
                    [Guid.NewGuid(), Guid.NewGuid()])
            ])
        {
            MerchantCategories = [new MerchantCategory(Guid.NewGuid(), "6012", "Mcc",
                new VisaMccMatch("6012", "Financial Institutions", 83, "October 2026"),
                "GroceryRetailer", "Ai", "Synthetic grocery merchant")],
            TransactionCategories = [new TransactionCategoryComparison(Guid.NewGuid(), "SUBSCRIPTION",
                new AiTransactionSuggestion("SUBSCRIPTION", "Monthly streaming plan."), "Ai")]
        };

        // Separate contexts, so the read comes from the database and not from tracked entities.
        await using (var context = new CreditInsightDbContext(_options))
        {
            await new SqlAnalysisResultRepository(context).StoreAsync(result, DateTimeOffset.UnixEpoch);
        }

        await using var readContext = new CreditInsightDbContext(_options);
        var stored = await new SqlAnalysisResultRepository(readContext).GetAsync(analysisId);

        Assert.NotNull(stored);
        Assert.Equal(result.AnalysisId, stored.AnalysisId);
        Assert.Equal(result.Status, stored.Status);
        Assert.Equal(result.Summary.TransactionCount, stored.Summary.TransactionCount);
        Assert.Equal(result.Summary.CurrencyTotals, stored.Summary.CurrencyTotals);
        Assert.Equal(result.Summary.Period, stored.Summary.Period);
        Assert.Equal(result.MerchantCategories, stored.MerchantCategories);
        Assert.Equal(result.TransactionCategories, stored.TransactionCategories);
        Assert.Equal(result.Flags.Count, stored.Flags.Count);
        for (var i = 0; i < result.Flags.Count; i++)
        {
            var expected = result.Flags[i];
            var actual = stored.Flags[i];
            Assert.Equal(
                (expected.RuleId, expected.Explanation, expected.Reason, expected.Severity),
                (actual.RuleId, actual.Explanation, actual.Reason, actual.Severity));
            Assert.Equal(expected.TransactionIds, actual.TransactionIds);
        }
    }

    [Fact]
    public async Task Diagnostics_AreSeparateFromResultAndAvailableForKnownInputs()
    {
        var id = await StoreInputAsync();
        await using var context = new CreditInsightDbContext(_options);
        var repository = new SqlAnalysisResultRepository(context);
        Assert.Empty((await repository.GetClaudeCallsAsync(id))!);
        Assert.Null(await repository.GetClaudeCallsAsync(Guid.NewGuid()));
        var call = new ClaudeCallDiagnostic("2026-01-01T00:00:00Z", "model", "v1", 12, 200, "", 2, 3,
            "sensitive request", "sensitive response", [new ClaudeInputDecision(0, ["tx"], "accepted", "rejected_low_confidence")]);
        var result = new TransactionAnalysisResult(id, AnalysisStatus.Completed, new AnalysisSummary(0, [], null), [])
            { ClaudeCalls = [call] };
        await repository.StoreAsync(result, DateTimeOffset.UnixEpoch);
        context.ChangeTracker.Clear();
        var calls = await repository.GetClaudeCallsAsync(id);
        Assert.Equal("sensitive response", Assert.Single(calls!).ResponseBody);
        Assert.Equal("tx", Assert.Single(Assert.Single(calls!).Inputs).TransactionIds[0]);
        Assert.Empty((await repository.GetAsync(id))!.ClaudeCalls);
        Assert.DoesNotContain("sensitive request", (await context.AnalysisResults.SingleAsync()).ResultJson);
        await context.AnalysisInputs.Where(x => x.AnalysisId == id).ExecuteDeleteAsync();
        Assert.Null(await repository.GetClaudeCallsAsync(id));
    }

    [Fact]
    public async Task Get_ReturnsNullForUnknownAnalysis()
    {
        await using var context = new CreditInsightDbContext(_options);

        Assert.Null(await new SqlAnalysisResultRepository(context).GetAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Store_WrapsDatabaseFailure()
    {
        // No stored input, so the foreign key rejects the result, as a real database failure would.
        var result = new TransactionAnalysisResult(
            Guid.NewGuid(), AnalysisStatus.Completed, new AnalysisSummary(0, [], null), []);
        await using var context = new CreditInsightDbContext(_options);

        var exception = await Assert.ThrowsAsync<AnalysisResultPersistenceException>(() =>
            new SqlAnalysisResultRepository(context).StoreAsync(result, DateTimeOffset.UnixEpoch));

        Assert.Equal("The analysis result could not be stored.", exception.Message);
    }

    private async Task<Guid> StoreInputAsync()
    {
        var analysisId = Guid.NewGuid();
        await using var context = new CreditInsightDbContext(_options);
        // Only the row is needed as the result's parent; the raw data blob is not involved.
        context.AnalysisInputs.Add(new AnalysisInputEntity
        {
            AnalysisId = analysisId,
            ProviderName = "Enable Banking",
            RetrievedAtUtc = DateTimeOffset.UnixEpoch,
            RawDataSha256 = new byte[RawDataHash.Length]
        });
        await context.SaveChangesAsync();
        return analysisId;
    }
}
