using CreditInsight.Application.Transactions;

namespace CreditInsight.Application.Abstractions;

/// <summary>Stores the normalized transactions of an analysis, one row per transaction.</summary>
public interface ITransactionRepository
{
    /// <exception cref="TransactionPersistenceException">The transactions could not be stored.</exception>
    Task StoreAsync(Guid analysisId, IReadOnlyList<Transaction> transactions, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the stored transactions of an analysis in raw-data order (account, page, index), or null when no
    /// analysis with that ID has been stored.
    /// </summary>
    Task<IReadOnlyList<Transaction>?> ListAsync(Guid analysisId, CancellationToken cancellationToken = default);
}

/// <summary>Represents a failure to store transactions, without exposing database details.</summary>
public sealed class TransactionPersistenceException(string message, Exception innerException)
    : Exception(message, innerException);
