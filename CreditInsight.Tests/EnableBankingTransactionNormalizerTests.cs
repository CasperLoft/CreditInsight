using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Application.Transactions;
using CreditInsight.Infrastructure.EnableBanking;
using CreditInsight.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CreditInsight.Tests;

public sealed class EnableBankingTransactionNormalizerTests
{
    private static readonly Guid AnalysisId = Guid.Parse("3f2b8c1e-7a4d-4e9b-9c2a-1d5e6f7a8b9c");

    private readonly CapturingLogger _logger = new();

    // Same data as CreditInsight.Analyser/src/test/resources/synthetic-transactions.json.
    private static readonly string[] SyntheticAccountAPages =
    [
        """
        {"transactions": [
          {"entry_reference": "ref-1", "transaction_amount": {"amount": "123.45", "currency": "DKK"},
           "credit_debit_indicator": "DBIT", "booking_date": "2026-01-02", "transaction_date": "2026-01-01",
           "value_date": "2026-01-03", "remittance_information": ["Overførsel, konto nr. 12345678", "Synthetic"]},
          {"transaction_amount": {"amount": "0.10", "currency": "EUR"}, "credit_debit_indicator": "CRDT"}
        ]}
        """,
        """
        {"transactions": [
          {"entry_reference": " ", "transaction_amount": {"amount": "10", "currency": "DKK"},
           "credit_debit_indicator": "DBIT", "remittance_information": null, "booking_date": null}
        ]}
        """
    ];

    private static readonly string[] SyntheticAccountBPages =
    [
        """{"transactions": []}""",
        """
        {"transactions": [{"entry_reference": "ref-4", "transaction_amount": {"amount": "99", "currency": "DKK"},
          "credit_debit_indicator": "CRDT", "remittance_information": []}]}
        """
    ];

    [Fact]
    public void MapsTransactionsAcrossAccountsAndPages()
    {
        var transactions = Normalize(Input(("account-a", SyntheticAccountAPages), ("account-b", SyntheticAccountBPages)));

        Assert.Equal(4, transactions.Count);

        var first = transactions[0];
        Assert.Equal("account-a", first.AccountId);
        Assert.Equal("ref-1", first.EntryReference);
        Assert.Equal(12345, first.AmountMinor);
        Assert.Equal("DKK", first.Currency);
        Assert.Equal(TransactionDirection.Debit, first.Direction);
        Assert.Equal(new DateOnly(2026, 1, 2), first.BookingDate);
        Assert.Equal(new DateOnly(2026, 1, 1), first.TransactionDate);
        Assert.Equal(new DateOnly(2026, 1, 3), first.ValueDate);
        Assert.Equal(["Overførsel, konto nr. 12345678", "Synthetic"], first.RemittanceInformation);
        Assert.Equal(new TransactionProvenance("account-a", 0, 0), first.Provenance);

        Assert.Null(transactions[1].EntryReference);
        Assert.Equal(10, transactions[1].AmountMinor);
        Assert.Equal(TransactionDirection.Credit, transactions[1].Direction);
        Assert.Empty(transactions[1].RemittanceInformation);
        Assert.Null(transactions[1].BookingDate);
        Assert.Equal(1, transactions[1].Provenance.Index);

        // A blank entry_reference counts as absent.
        Assert.Null(transactions[2].EntryReference);
        Assert.Empty(transactions[2].RemittanceInformation);
        Assert.Equal(1, transactions[2].Provenance.PageOrder);

        Assert.Equal("account-b", transactions[3].AccountId);
        Assert.Equal("ref-4", transactions[3].EntryReference);
        Assert.Equal(new TransactionProvenance("account-b", 1, 0), transactions[3].Provenance);
    }

    [Fact]
    public void AcceptsEmptyTransactions()
    {
        Assert.Empty(Normalize(Input(("a", ["""{"transactions":[]}"""]))));
    }

    [Fact]
    public void AcceptsNoPages()
    {
        Assert.Empty(Normalize(Input()));
    }

    [Fact]
    public void ReadsCounterpartyFromTheOtherParty()
    {
        var transactions = Normalize(Input(("a", [Page(
            """{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT","creditor":{"name":"Shop"},"debtor":{"name":"Me"}}""",
            """{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"CRDT","creditor":{"name":"Me"},"debtor":{"name":"Employer"}}""",
            """{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"CRDT"}""")])));

        Assert.Equal("Shop", transactions[0].Counterparty);
        Assert.Equal("Employer", transactions[1].Counterparty);
        Assert.Null(transactions[2].Counterparty);
    }

    [Theory]
    [InlineData("5411")]
    [InlineData("0742")]
    [InlineData("0000")]
    public void ReadsMerchantCategoryCode(string code)
    {
        var transactions = Normalize(Input(("a", [Page(
            $$"""{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT","merchant_category_code":"{{code}}"}""",
            """{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT","merchant_category_code":null}""",
            """{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT"}""")])));

        Assert.Equal(code, transactions[0].MerchantCategoryCode);
        Assert.Null(transactions[1].MerchantCategoryCode);
        Assert.Null(transactions[2].MerchantCategoryCode);
        Assert.Empty(_logger.Warnings);
    }

    [Theory]
    [InlineData("\"541\"")]
    [InlineData("\"54111\"")]
    [InlineData("\"54a1\"")]
    [InlineData("\" \"")]
    [InlineData("5411")]
    [InlineData("\"\"")]
    public void PreservesPresenceAndLogsMalformedMerchantCategoryCode(string json)
    {
        var transactions = Normalize(Input(("a", [Page(
            $$"""{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT","merchant_category_code":{{json}}}""")])));

        Assert.Equal(string.Empty, Assert.Single(transactions).MerchantCategoryCode);
        Assert.Contains("merchant_category_code", Assert.Single(_logger.Warnings));
    }

    [Theory]
    [InlineData("DKK", "123.45", 12345)]
    [InlineData("DKK", "5", 500)]
    [InlineData("JPY", "500", 500)]
    [InlineData("KWD", "1.234", 1234)]
    [InlineData("EUR", "0.10", 10)]
    public void ConvertsAmountsToMinorUnitsByCurrency(string currency, string amount, long expected)
    {
        var transactions = Normalize(Input(("a", [Page(Transaction(amount, currency))])));

        Assert.Equal(expected, transactions.Single().AmountMinor);
    }

    [Theory]
    [InlineData("DKK", "1.234")]
    [InlineData("JPY", "1.5")]
    [InlineData("DKK", "99999999999999999999")]
    public void RejectsAmountsThatWouldNeedRounding(string currency, string amount)
    {
        var exception = Assert.Throws<TransactionNormalizationException>(
            () => Normalize(Input(("a", [Page(Transaction(amount, currency))]))));

        Assert.Contains("amount", exception.Message);
    }

    [Fact]
    public void AcceptsSignedDebitAmountsAsUnsigned()
    {
        var transaction = Normalize(Input(("a", [Page(Transaction("-120.00", "DKK"))]))).Single();

        Assert.Equal(12000, transaction.AmountMinor);
        Assert.Equal(TransactionDirection.Debit, transaction.Direction);
    }

    [Fact]
    public void RejectsNegativeCreditAmounts()
    {
        AssertInvalid(
            Input(("a", [Page("""{"transaction_amount":{"amount":"-5","currency":"DKK"},"credit_debit_indicator":"CRDT"}""")])),
            "negative");
    }

    [Theory]
    [InlineData("DK")]
    [InlineData("DKKX")]
    [InlineData("D1K")]
    public void RejectsCurrenciesThatAreNotThreeLetterCodes(string currency)
    {
        AssertInvalid(Input(("a", [Page(Transaction("1", currency))])), "currency");
    }

    [Fact]
    public void RejectsIdentifiersTooLongToStore()
    {
        AssertInvalid(
            Input((new string('a', TransactionColumnLimits.AccountId + 1), [Page(Transaction("1", "DKK"))])),
            "account ID is too long");
        AssertInvalid(
            Input(("a", [Page(Transaction("1", "DKK", entryReference: new string('r', TransactionColumnLimits.EntryReference + 1)))])),
            "entry_reference is too long");
    }

    [Fact]
    public void AcceptsIdentifiersAtTheStorageLimit()
    {
        var accountId = new string('a', TransactionColumnLimits.AccountId);
        var reference = new string('r', TransactionColumnLimits.EntryReference);

        var transaction = Normalize(Input((accountId, [Page(Transaction("1", "DKK", entryReference: reference))]))).Single();

        Assert.Equal(accountId, transaction.AccountId);
        Assert.Equal(reference, transaction.EntryReference);
    }

    [Fact]
    public void ShortensOverlongCounterpartyNamesToTheStorageLimit()
    {
        var longName = new string('n', TransactionColumnLimits.Counterparty + 100);
        // An emoji is a surrogate pair; one starting at the last allowed position must not be split.
        var nameWithPairAtLimit = new string('n', TransactionColumnLimits.Counterparty - 1) + "😀tail";

        var transactions = Normalize(Input(("a", [Page(
            $$$"""{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT","creditor":{"name":"{{{longName}}}"}}""",
            $$$"""{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT","creditor":{"name":"{{{nameWithPairAtLimit}}}"}}""")])));

        Assert.Equal(longName[..TransactionColumnLimits.Counterparty], transactions[0].Counterparty);
        Assert.Equal(new string('n', TransactionColumnLimits.Counterparty - 1), transactions[1].Counterparty);
    }

    [Fact]
    public void RejectsRepeatedPageOrderWithinAnAccount()
    {
        var page = Page(Transaction("1", "DKK"));
        var input = Input() with
        {
            RawProviderResponsePages =
            [
                new RawProviderResponsePage("a", 0, page, DateTimeOffset.UnixEpoch),
                new RawProviderResponsePage("a", 0, page, DateTimeOffset.UnixEpoch)
            ]
        };

        AssertInvalid(input, "page order must be unique");
    }

    [Fact]
    public void AllowsTheSamePageOrderInDifferentAccounts()
    {
        var transactions = Normalize(Input(("a", [Page(Transaction("1", "DKK"))]), ("b", [Page(Transaction("1", "DKK"))])));

        Assert.Equal(2, transactions.Count);
        Assert.NotEqual(transactions[0].TransactionId, transactions[1].TransactionId);
    }

    [Fact]
    public void GivesTheSameIdsWhenTheSameInputIsNormalizedAgain()
    {
        var input = Input(("account-a", SyntheticAccountAPages), ("account-b", SyntheticAccountBPages));

        Assert.Equal(
            Normalize(input).Select(x => x.TransactionId),
            Normalize(input).Select(x => x.TransactionId));
    }

    [Fact]
    public void GivesEveryTransactionItsOwnIdAndTiesIdsToTheAnalysis()
    {
        var input = Input(("account-a", SyntheticAccountAPages), ("account-b", SyntheticAccountBPages));
        var ids = Normalize(input).Select(x => x.TransactionId).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());

        var other = input with { AnalysisId = Guid.NewGuid() };
        Assert.Empty(ids.Intersect(Normalize(other).Select(x => x.TransactionId)));
    }

    [Fact]
    public void KeepsAReferencedTransactionIdWhenItsPositionChanges()
    {
        var withReference = Transaction("1", "DKK", entryReference: "ref-x");
        var firstId = Normalize(Input(("a", [Page(withReference)]))).Single().TransactionId;
        var movedId = Normalize(Input(("a", [Page(Transaction("2", "DKK")), Page(withReference)])))
            .Single(x => x.EntryReference == "ref-x").TransactionId;

        Assert.Equal(firstId, movedId);
    }

    [Fact]
    public void LogsAndKeepsDuplicateEntryReferencesAcrossPages()
    {
        var duplicate = Transaction("1", "DKK", entryReference: "dup");
        var transactions = Normalize(Input(("a", [Page(duplicate), Page(duplicate)])));

        Assert.Equal(2, transactions.Count);
        Assert.NotEqual(transactions[0].TransactionId, transactions[1].TransactionId);
        var log = Assert.Single(_logger.Warnings);
        Assert.Contains("Duplicate entry_reference", log);
        Assert.Contains("page 1 index 0 repeats page 0 index 0", log);
    }

    [Fact]
    public void LogsPossibleDuplicatesWithoutEntryReferenceAcrossPagesOnly()
    {
        var same = Transaction("1", "DKK");

        Normalize(Input(("a", [Page(same, same)])));
        Assert.Empty(_logger.Warnings);

        Normalize(Input(("a", [Page(same), Page(same)])));
        Assert.Contains("Possible duplicate", Assert.Single(_logger.Warnings));
    }

    [Fact]
    public void DoesNotTreatTheSameReferenceInDifferentAccountsAsDuplicate()
    {
        var shared = Transaction("1", "DKK", entryReference: "same");
        var transactions = Normalize(Input(("a", [Page(shared)]), ("b", [Page(shared)])));

        Assert.Empty(_logger.Warnings);
        Assert.NotEqual(transactions[0].TransactionId, transactions[1].TransactionId);
    }

    [Fact]
    public void RejectsInvalidInputWithoutIncludingItsContents()
    {
        AssertInvalid(Input(("a", ["{secret"])), "valid JSON");
        AssertInvalid(Input(("a", ["[]"])), "object");
        AssertInvalid(Input(("a", ["{}"])), "transactions");
        AssertInvalid(Input((" ", [Page()])), "account ID");
        AssertInvalid(Input(("a", [Page(Transaction("secret", "DKK"))])), "amount");
        AssertInvalid(
            Input(("a", [Page("""{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT","booking_date":"2026-02-30"}""")])),
            "booking_date");
        AssertInvalid(
            Input(("a", [Page("""{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT","booking_date":" "}""")])),
            "booking_date");
        AssertInvalid(
            Input(("a", [Page("""{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"OTHER"}""")])),
            "credit_debit_indicator");
        AssertInvalid(
            Input(("a", [Page("""{"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT","remittance_information":[1]}""")])),
            "remittance_information");
        AssertInvalid(
            Input(("a", [Page("""{"credit_debit_indicator":"DBIT"}""")])),
            "currency");
    }

    [Fact]
    public void ReturnsNoPartialResultWhenALaterTransactionIsInvalid()
    {
        var input = Input(("a", [Page(Transaction("1", "DKK")), Page(Transaction("secret", "DKK"))]));

        Assert.Throws<TransactionNormalizationException>(() => Normalize(input));
    }

    private void AssertInvalid(AnalysisInput input, string expectedDetail)
    {
        var exception = Assert.Throws<TransactionNormalizationException>(() => Normalize(input));

        Assert.Contains(expectedDetail, exception.Message);
        Assert.DoesNotContain("secret", exception.Message);
    }

    private IReadOnlyList<Transaction> Normalize(AnalysisInput input)
    {
        _logger.Warnings.Clear();
        return new EnableBankingTransactionNormalizer(_logger).Normalize(input);
    }

    private static AnalysisInput Input(params (string AccountId, string[] Pages)[] accounts) => new(
        AnalysisId,
        "Enable Banking",
        ProviderSessionId: null,
        RawProviderSessionJson: "{}",
        DateTimeOffset.UnixEpoch,
        accounts.SelectMany(account => account.Pages.Select((json, pageOrder) =>
            new RawProviderResponsePage(account.AccountId, pageOrder, json, DateTimeOffset.UnixEpoch))).ToList());

    private static string Page(params string[] transactions) =>
        $$"""{"transactions":[{{string.Join(',', transactions)}}]}""";

    private static string Transaction(string amount, string currency, string? entryReference = null) =>
        $$"""
        {{{(entryReference is null ? "" : $"\"entry_reference\":\"{entryReference}\",")}}"transaction_amount":{"amount":"{{amount}}","currency":"{{currency}}"},"credit_debit_indicator":"DBIT"}
        """;

    private sealed class CapturingLogger : ILogger<EnableBankingTransactionNormalizer>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
