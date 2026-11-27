using CreditInsight.Application.Transactions;

namespace CreditInsight.Application.Abstractions;

/// <summary>Stores the normalized transactions of an analysis, one row per transaction.</summary>
public interface ITransactionRepository
{
    /// <exception cref="TransactionPersistenceException">The transactions could not be stored.</exception>
    Task StoreAsync(Guid analysisId, IReadOnlyList<Transaction> transactions, CancellationToken cancellationToken = default);
}

/// <summary>Represents a failure to store transactions, without exposing database details.</summary>
public sealed class TransactionPersistenceException(string message, Exception innerException)
    : Exception(message, innerException);
