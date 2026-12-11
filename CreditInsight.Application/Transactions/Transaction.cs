namespace CreditInsight.Application.Transactions;

/// <summary>
/// One bank transaction in a provider-neutral shape. Provider pagination does not appear here, except in
/// <see cref="Provenance"/>, which is for audit only.
/// </summary>
/// <param name="TransactionId">Stable ID, derived from the analysis and the transaction's provider reference, so the
/// same stored input always normalizes to the same IDs. This is what flags refer to.</param>
/// <param name="AmountMinor">Absolute amount in minor units of <paramref name="Currency"/>. The sign is in
/// <paramref name="Direction"/>.</param>
/// <param name="Counterparty">Name of the other party, when the provider supplies one.</param>
/// <param name="MerchantCategoryCode">Four ASCII digits when valid, null when absent, or an empty string
/// when supplied but invalid. The empty value preserves field presence without forwarding malformed text.</param>
public sealed record Transaction(
    Guid TransactionId,
    string AccountId,
    string? EntryReference,
    long AmountMinor,
    string Currency,
    TransactionDirection Direction,
    DateOnly? BookingDate,
    DateOnly? TransactionDate,
    DateOnly? ValueDate,
    string? Counterparty,
    IReadOnlyList<string> RemittanceInformation,
    string? MerchantCategoryCode,
    TransactionProvenance Provenance);

public enum TransactionDirection
{
    Credit,
    Debit
}

/// <summary>
/// Where the transaction sits in the raw analysis blob. Never sent to the Analyser and never part of a flag.
/// </summary>
public sealed record TransactionProvenance(string AccountId, int PageOrder, int Index);
