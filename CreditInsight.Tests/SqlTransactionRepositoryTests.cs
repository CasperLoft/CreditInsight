using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Transactions;
using CreditInsight.Infrastructure.Persistence;
using CreditInsight.Infrastructure.RawData;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Tests;

public sealed class SqlTransactionRepositoryTests : IAsyncLifetime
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

    [Theory]
    [InlineData("5411", "5411")]
    [InlineData("0742", "0742")]
    [InlineData("0000", "0000")]
    [InlineData("", null)]
    public async Task Store_WritesOneRowPerTransactionWithItsProvenancePointer(string inputMcc, string? storedMcc)
    {
        var analysisId = await StoreInputAsync();
        var full = new Transaction(
            Guid.NewGuid(), "account-1", "ref-1", 12345, "DKK", TransactionDirection.Debit,
            new DateOnly(2026, 1, 2), new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 3), "Shop",
            ["Overførsel, konto nr. 12345678", "Synthetic"], inputMcc, new TransactionProvenance("account-1", 3, 7));
        var sparse = new Transaction(
            Guid.NewGuid(), "account-2", null, 10, "EUR", TransactionDirection.Credit,
            null, null, null, null, [], null, new TransactionProvenance("account-2", 0, 0));

        await using (var context = new CreditInsightDbContext(_options))
        {
            await new SqlTransactionRepository(context).StoreAsync(analysisId, [full, sparse]);
        }

        // A separate context, so the rows come from the database and not from tracked entities.
        await using var read = new CreditInsightDbContext(_options);
        var rows = await read.Transactions.AsNoTracking().OrderBy(x => x.AmountMinor).ToListAsync();
        Assert.Equal(2, rows.Count);

        var sparseRow = rows[0];
        Assert.Equal((sparse.TransactionId, analysisId, "account-2", (string?)null), (sparseRow.TransactionId, sparseRow.AnalysisId, sparseRow.AccountId, sparseRow.EntryReference));
        Assert.Equal(TransactionDirection.Credit, sparseRow.Direction);
        Assert.Null(sparseRow.BookingDate);
        Assert.Null(sparseRow.Counterparty);
        Assert.Null(sparseRow.MerchantCategoryCode);
        Assert.Null(sparseRow.Description);

        var fullRow = rows[1];
        Assert.Equal(full.TransactionId, fullRow.TransactionId);
        Assert.Equal(("ref-1", 12345L, "DKK", TransactionDirection.Debit), (fullRow.EntryReference, fullRow.AmountMinor, fullRow.Currency, fullRow.Direction));
        Assert.Equal((new DateOnly(2026, 1, 2), new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 3)),
            (fullRow.BookingDate!.Value, fullRow.TransactionDate!.Value, fullRow.ValueDate!.Value));
        Assert.Equal("Shop", fullRow.Counterparty);
        Assert.Equal(storedMcc, fullRow.MerchantCategoryCode);
        Assert.Equal("Overførsel, konto nr. 12345678\nSynthetic", fullRow.Description);
        Assert.Equal(("account-1", 3, 7), (fullRow.SourceAccountId, fullRow.SourcePageOrder, fullRow.SourceIndex));
    }

    [Fact]
    public async Task Store_WithoutTransactionsWritesNothing()
    {
        var analysisId = await StoreInputAsync();

        await using var context = new CreditInsightDbContext(_options);
        await new SqlTransactionRepository(context).StoreAsync(analysisId, []);

        Assert.Empty(await context.Transactions.ToListAsync());
    }

    [Fact]
    public async Task Store_WhenTheAnalysisInputIsMissing_ThrowsPersistenceExceptionWithoutDatabaseDetails()
    {
        await using var context = new CreditInsightDbContext(_options);
        var transaction = new Transaction(
            Guid.NewGuid(), "account-1", null, 1, "DKK", TransactionDirection.Debit,
            null, null, null, null, [], null, new TransactionProvenance("account-1", 0, 0));

        var exception = await Assert.ThrowsAsync<TransactionPersistenceException>(() =>
            new SqlTransactionRepository(context).StoreAsync(Guid.NewGuid(), [transaction]));

        Assert.Equal("The transactions could not be stored.", exception.Message);
    }

    [Fact]
    public async Task Store_RollsBackEveryRowWhenOneCannotBeStored()
    {
        var analysisId = await StoreInputAsync();
        var first = new Transaction(
            Guid.NewGuid(), "account-1", null, 1, "DKK", TransactionDirection.Debit,
            null, null, null, null, [], null, new TransactionProvenance("account-1", 0, 0));
        // Same ID as the first one: the second insert violates the primary key.
        var duplicateId = first with { Provenance = new TransactionProvenance("account-1", 0, 1) };

        await using (var context = new CreditInsightDbContext(_options))
        {
            await Assert.ThrowsAnyAsync<Exception>(() =>
                new SqlTransactionRepository(context).StoreAsync(analysisId, [first, duplicateId]));
        }

        await using var read = new CreditInsightDbContext(_options);
        Assert.Empty(await read.Transactions.ToListAsync());
    }

    [Fact]
    public async Task List_ReturnsStoredTransactionsInRawDataOrder()
    {
        var analysisId = await StoreInputAsync();
        var otherAnalysisId = await StoreInputAsync();
        var later = new Transaction(
            Guid.NewGuid(), "account-1", "ref-2", 500, "DKK", TransactionDirection.Credit,
            new DateOnly(2026, 2, 1), null, null, "Employer", ["Salary", "February"], "5411",
            new TransactionProvenance("account-1", 1, 0));
        var earlier = new Transaction(
            Guid.NewGuid(), "account-1", null, 25, "DKK", TransactionDirection.Debit,
            null, null, null, null, [], null, new TransactionProvenance("account-1", 0, 2));
        var other = earlier with { TransactionId = Guid.NewGuid() };

        await using (var context = new CreditInsightDbContext(_options))
        {
            var repository = new SqlTransactionRepository(context);
            await repository.StoreAsync(analysisId, [later, earlier]);
            await repository.StoreAsync(otherAnalysisId, [other]);
        }

        await using var read = new CreditInsightDbContext(_options);
        var listed = await new SqlTransactionRepository(read).ListAsync(analysisId);

        Assert.NotNull(listed);
        Assert.Equal([earlier.TransactionId, later.TransactionId], listed.Select(x => x.TransactionId));
        var salary = listed[1];
        Assert.Equal(("ref-2", 500L, TransactionDirection.Credit, "Employer", "5411"),
            (salary.EntryReference, salary.AmountMinor, salary.Direction, salary.Counterparty, salary.MerchantCategoryCode));
        Assert.Equal(["Salary", "February"], salary.RemittanceInformation);
        Assert.Equal(later.Provenance, salary.Provenance);
        Assert.Empty(listed[0].RemittanceInformation);
    }

    [Fact]
    public async Task List_DistinguishesUnknownAnalysisFromOneWithoutTransactions()
    {
        var analysisId = await StoreInputAsync();
        await using var context = new CreditInsightDbContext(_options);
        var repository = new SqlTransactionRepository(context);

        Assert.Empty((await repository.ListAsync(analysisId))!);
        Assert.Null(await repository.ListAsync(Guid.NewGuid()));
    }

    private async Task<Guid> StoreInputAsync()
    {
        var analysisId = Guid.NewGuid();
        await using var context = new CreditInsightDbContext(_options);
        // Only the row is needed as the transactions' parent; the raw data blob is not involved.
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
