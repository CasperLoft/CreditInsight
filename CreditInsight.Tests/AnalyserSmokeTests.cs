using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CreditInsight.Tests;

/// <summary>
/// Calls a running Java analyser (CreditInsight.Analyser) through the production DI registration, verifying the
/// .NET to Java request/response path over the shared contract. Runs only when
/// <see cref="AnalyserSmokeFactAttribute.AddressVariable"/> is set; see the README.
/// </summary>
public sealed class AnalyserSmokeTests
{
    [AnalyserSmokeFact]
    public async Task Analyse_ReturnsPlaceholderResultFromRunningAnalyser()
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

        var result = await client.AnalyseAsync(new TransactionAnalysisRequest(analysisId,
        [
            new NormalisedTransaction("tx-1", "account-1", new DateOnly(2026, 10, 26), -1_250_050, "DKK", "Rent")
        ]));

        Assert.Equal(analysisId, result.AnalysisId);
        Assert.Equal(AnalysisStatus.Completed, result.Status);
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
