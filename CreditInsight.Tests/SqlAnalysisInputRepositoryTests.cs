using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Tests;

public sealed class SqlAnalysisInputRepositoryTests
{
    [Fact]
    public async Task StoreAndGet_PreservesRawProviderResponsePagesAndOrdering()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<CreditInsightDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new CreditInsightDbContext(options);
        await context.Database.EnsureCreatedAsync();
        var repository = new SqlAnalysisInputRepository(context);
        var analysisId = Guid.NewGuid();
        var retrievedAtUtc = new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);
        var input = new AnalysisInput(
            analysisId,
            "Enable Banking",
            "provider-session-1",
            "{\"session_id\":\"provider-session-1\"}",
            retrievedAtUtc,
            [
                new RawProviderResponsePage("account-b", 1, "{\"page\":2}", retrievedAtUtc),
                new RawProviderResponsePage("account-b", 0, "{\"page\":1}", retrievedAtUtc),
                new RawProviderResponsePage("account-a", 0, "{\"page\":1}", retrievedAtUtc)
            ]);

        await repository.StoreAsync(input);
        var stored = await repository.GetAsync(analysisId);

        Assert.NotNull(stored);
        Assert.Equal(input.RawProviderSessionJson, stored.RawProviderSessionJson);
        Assert.Equal(input.ProviderSessionId, stored.ProviderSessionId);
        Assert.Equal(input.RetrievedAtUtc, stored.RetrievedAtUtc);
        Assert.Collection(stored.RawProviderResponsePages,
            page => Assert.Equal(("account-a", 0, "{\"page\":1}"), (page.AccountId, page.PageOrder, page.RawJson)),
            page => Assert.Equal(("account-b", 0, "{\"page\":1}"), (page.AccountId, page.PageOrder, page.RawJson)),
            page => Assert.Equal(("account-b", 1, "{\"page\":2}"), (page.AccountId, page.PageOrder, page.RawJson)));
    }

    [Fact]
    public async Task Store_WrapsDatabaseFailure()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<CreditInsightDbContext>()
            .UseSqlite(connection)
            .Options;
        var input = new AnalysisInput(Guid.NewGuid(), "Enable Banking", null, "{}", DateTimeOffset.UnixEpoch, []);
        await using (var context = new CreditInsightDbContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            await new SqlAnalysisInputRepository(context).StoreAsync(input);
        }

        // A second context on the same database hits the primary key, as a real database failure would.
        await using var secondContext = new CreditInsightDbContext(options);
        var exception = await Assert.ThrowsAsync<AnalysisInputPersistenceException>(() =>
            new SqlAnalysisInputRepository(secondContext).StoreAsync(input));

        Assert.Equal("The analysis input could not be stored.", exception.Message);
    }
}
