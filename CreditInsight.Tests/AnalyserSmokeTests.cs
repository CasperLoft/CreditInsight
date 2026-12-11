using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Infrastructure;
using CreditInsight.Infrastructure.EnableBanking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CreditInsight.Tests;

/// <summary>
/// Calls a running Java analyser (CreditInsight.Analyser) through the production DI registration, verifying the
/// .NET to Java request/response path over the shared contract. Runs only when
/// <see cref="AnalyserSmokeFactAttribute.AddressVariable"/> is set; see the README.
/// </summary>
public sealed class AnalyserSmokeTests
{
    [AnalyserSmokeFact]
    public async Task Analyse_ReturnsFlagsAndMerchantEvidenceFromRunningServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                // AddInfrastructure requires a connection string; this test never opens it.
                ["ConnectionStrings:CreditInsight"] = "Server=localhost;Database=Unused",
                ["AnalysisService:Address"] = Environment.GetEnvironmentVariable(AnalyserSmokeFactAttribute.AddressVariable),
                ["AnalysisService:TimeoutSeconds"] = "10"
            })
            .Build();
        await using var services = new ServiceCollection()
            .AddInfrastructure(configuration)
            .BuildServiceProvider(validateScopes: true);
        await using var scope = services.CreateAsyncScope();
        var client = scope.ServiceProvider.GetRequiredService<ITransactionAnalysisClient>();
        var analysisId = Guid.NewGuid();
        var retrievedAtUtc = DateTimeOffset.UtcNow;

        // Synthetic Enable Banking pages: the second transaction of each page matches the account-transfer rule,
        // once with and once without a provider entry reference. They are normalized in .NET, so the analyser only
        // ever sees typed transactions.
        var transactions = new EnableBankingTransactionNormalizer(NullLogger<EnableBankingTransactionNormalizer>.Instance).Normalize(new AnalysisInput(
            analysisId,
            "Enable Banking",
            "session-1",
            """{"session_id":"session-1","accounts":["account-1"]}""",
            retrievedAtUtc,
            [
                new RawProviderResponsePage("account-1", 0, """
                    {"transactions":[
                      {"entry_reference":"ref-1","transaction_amount":{"amount":"10.00","currency":"DKK"},"credit_debit_indicator":"DBIT","merchant_category_code":"5411","remittance_information":["Groceries"]},
                      {"entry_reference":"ref-2","transaction_amount":{"amount":"500.00","currency":"DKK"},"credit_debit_indicator":"DBIT","merchant_category_code":"invalid","remittance_information":["Overførsel, konto nr. 12345678"]}
                    ],"continuation_key":"next"}
                    """, retrievedAtUtc),
                new RawProviderResponsePage("account-1", 1, """
                    {"transactions":[
                      {"transaction_amount":{"amount":"1.00","currency":"DKK"},"credit_debit_indicator":"CRDT","merchant_category_code":null},
                      {"transaction_amount":{"amount":"75.00","currency":"DKK"},"credit_debit_indicator":"DBIT","creditor":{"name":"Synthetic Merchant"},"remittance_information":["overførsel, konto nr. 87654321"]},
                      {"transaction_amount":{"amount":"2.00","currency":"DKK"},"credit_debit_indicator":"DBIT","merchant_category_code":"0742"},
                      {"transaction_amount":{"amount":"3.00","currency":"DKK"},"credit_debit_indicator":"DBIT","merchant_category_code":"0000"}
                    ]}
                    """, retrievedAtUtc)
            ]));

        var result = await client.AnalyseAsync(analysisId, transactions);

        Assert.Equal(analysisId, result.AnalysisId);
        Assert.Equal(AnalysisStatus.Completed, result.Status);
        Assert.Equal(6, result.Summary.TransactionCount);
        // In: 1.00. Out: 10.00 + 500.00 + 75.00 + 2.00 + 3.00.
        // No transaction is categorized as income, so all debits are other spending.
        Assert.Equal(
            [new CurrencyTotal("DKK", 100, 59_000, -58_900, new CurrencyBudget(0, 0, 59_000, 0, -59_000))],
            result.Summary.CurrencyTotals);
        // The synthetic transactions have no dates.
        Assert.Null(result.Summary.Period);
        Assert.Collection(result.Flags,
            flag =>
            {
                Assert.Equal("POSSIBLE_ACCOUNT_TRANSFER", flag.RuleId);
                Assert.False(string.IsNullOrWhiteSpace(flag.Explanation));
                Assert.False(string.IsNullOrWhiteSpace(flag.Reason));
                Assert.Equal([transactions[1].TransactionId], flag.TransactionIds);
            },
            flag => Assert.Equal([transactions[3].TransactionId], flag.TransactionIds));

        var categories = result.MerchantCategories.ToDictionary(category => category.TransactionId);
        Assert.Equal(transactions.Count, categories.Count);
        Assert.Equal("", categories[transactions[1].TransactionId].MerchantCategoryCode);
        Assert.Null(categories[transactions[2].TransactionId].MerchantCategoryCode);
        Assert.Null(categories[transactions[3].TransactionId].MerchantCategoryCode);
        Assert.Equal("0742", categories[transactions[4].TransactionId].MerchantCategoryCode);
        Assert.Equal("0000", categories[transactions[5].TransactionId].MerchantCategoryCode);

        if (Environment.GetEnvironmentVariable("CREDITINSIGHT_EXPECT_COUNTERPARTIES_UNAVAILABLE") == "1")
        {
            Assert.Equal(CategorizationStatus.Unknown, result.CategorizationStatus);
            Assert.All(categories.Values, category => Assert.Equal("Unknown", category.MerchantLabel));
            return;
        }

        Assert.Equal(CategorizationStatus.Incomplete, result.CategorizationStatus);
        var grocery = categories[transactions[0].TransactionId];
        Assert.Equal("5411", grocery.MerchantCategoryCode);
        Assert.Equal("5411", grocery.VisaMatch?.Code);
        Assert.Equal("GroceryRetailer", grocery.MerchantLabel);
        Assert.Equal("Mcc", grocery.MerchantLabelSource);
        Assert.Equal("0742", categories[transactions[4].TransactionId].VisaMatch?.Code);
        Assert.Null(categories[transactions[5].TransactionId].VisaMatch);
        Assert.All(transactions.Skip(1), transaction =>
            Assert.Equal("Unknown", categories[transaction.TransactionId].MerchantLabel));
    }
}

/// <summary>Skips the test unless the address of a running analyser is configured.</summary>
public sealed class AnalyserSmokeFactAttribute : FactAttribute
{
    public const string AddressVariable = "CREDITINSIGHT_ANALYSER_ADDRESS";

    public AnalyserSmokeFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(AddressVariable)))
        {
            Skip = $"Set {AddressVariable} (e.g. http://localhost:9090) and start CreditInsight.Analyser to run.";
        }
    }
}
