namespace CreditInsight.Infrastructure.Persistence;

/// <summary>
/// Column lengths of the Transactions table. The normalizer checks against the same values, so data that would not
/// fit fails as invalid input instead of as a database error.
/// </summary>
public static class TransactionColumnLimits
{
    public const int AccountId = 256;
    public const int EntryReference = 256;
    public const int Currency = 8;
    public const int Counterparty = 512;
    public const int MerchantCategoryCode = 4;
}
