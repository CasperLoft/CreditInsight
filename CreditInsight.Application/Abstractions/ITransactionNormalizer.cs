using CreditInsight.Application.OpenBanking;
using CreditInsight.Application.Transactions;

namespace CreditInsight.Application.Abstractions;

/// <summary>Turns the stored provider data into provider-neutral transactions.</summary>
public interface ITransactionNormalizer
{
    /// <exception cref="TransactionNormalizationException">
    /// The input is malformed. No partial result is returned.
    /// </exception>
    IReadOnlyList<Transaction> Normalize(AnalysisInput input);
}

/// <summary>
/// The provider data could not be normalized. The message names the invalid field, never its value, because
/// provider payloads contain personal data.
/// </summary>
public sealed class TransactionNormalizationException(string message) : Exception(message);
