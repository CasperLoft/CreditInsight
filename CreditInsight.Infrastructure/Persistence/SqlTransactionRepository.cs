using System.Data.Common;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Transactions;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Infrastructure.Persistence;

/// <summary>Stores one row per normalized transaction, in a single save, so an analysis has all of its rows or none.</summary>
public sealed class SqlTransactionRepository(CreditInsightDbContext dbContext) : ITransactionRepository
{
    public async Task StoreAsync(
        Guid analysisId,
        IReadOnlyList<Transaction> transactions,
        CancellationToken cancellationToken = default)
    {
        dbContext.Transactions.AddRange(transactions.Select(transaction => new TransactionEntity
        {
            TransactionId = transaction.TransactionId,
            AnalysisId = analysisId,
            AccountId = transaction.AccountId,
            EntryReference = transaction.EntryReference,
            AmountMinor = transaction.AmountMinor,
            Currency = transaction.Currency,
            Direction = transaction.Direction,
            BookingDate = transaction.BookingDate,
            TransactionDate = transaction.TransactionDate,
            ValueDate = transaction.ValueDate,
            Counterparty = transaction.Counterparty,
            MerchantCategoryCode = transaction.MerchantCategoryCode is { Length: > 0 } code ? code : null,
            Description = transaction.RemittanceInformation.Count == 0
                ? null
                : string.Join('\n', transaction.RemittanceInformation),
            SourceAccountId = transaction.Provenance.AccountId,
            SourcePageOrder = transaction.Provenance.PageOrder,
            SourceIndex = transaction.Provenance.Index
        }));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        // Database messages can contain server names and statement details, so callers get a generic message.
        catch (Exception exception) when (exception is DbUpdateException or DbException)
        {
            throw new TransactionPersistenceException("The transactions could not be stored.", exception);
        }
    }

    public async Task<IReadOnlyList<Transaction>?> ListAsync(Guid analysisId, CancellationToken cancellationToken = default)
    {
        if (!await dbContext.AnalysisInputs.AnyAsync(x => x.AnalysisId == analysisId, cancellationToken))
        {
            return null;
        }

        var rows = await dbContext.Transactions
            .AsNoTracking()
            .Where(x => x.AnalysisId == analysisId)
            .OrderBy(x => x.SourceAccountId)
            .ThenBy(x => x.SourcePageOrder)
            .ThenBy(x => x.SourceIndex)
            .ToListAsync(cancellationToken);

        return rows.Select(row => new Transaction(
            row.TransactionId,
            row.AccountId,
            row.EntryReference,
            row.AmountMinor,
            row.Currency,
            row.Direction,
            row.BookingDate,
            row.TransactionDate,
            row.ValueDate,
            row.Counterparty,
            row.Description is null ? [] : row.Description.Split('\n'),
            row.MerchantCategoryCode,
            new TransactionProvenance(row.SourceAccountId, row.SourcePageOrder, row.SourceIndex))).ToList();
    }
}
