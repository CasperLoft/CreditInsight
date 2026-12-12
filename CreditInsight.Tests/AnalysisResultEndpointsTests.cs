using System.Net;
using System.Text.Json;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using Microsoft.AspNetCore.Hosting;
using static CreditInsight.Tests.OpenBankingEndpointsTests;

namespace CreditInsight.Tests;

public sealed class AnalysisResultEndpointsTests
{
    [Fact]
    public async Task StoredResult_ReturnsThePublicModelWithStringEnumsAndTransactionIds()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var id = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        await factory.AnalysisResults.StoreAsync(new TransactionAnalysisResult(id, AnalysisStatus.Completed,
            new AnalysisSummary(2, [new CurrencyTotal("DKK", 1200, 300, 900)],
                new AnalysisPeriod(new DateOnly(2026, 9, 1), new DateOnly(2026, 11, 30))),
            [new AnalysisFlag("RULE", "Explanation", "Reason", FlagSeverity.High, [transactionId])])
        {
            MerchantCategories = [new MerchantCategory(transactionId, "6012", "Mcc",
                new VisaMccMatch("6012", "Financial Institutions", 83, "October 2026"),
                "GroceryRetailer", "Ai", "Synthetic grocery merchant")]
        }, DateTimeOffset.UtcNow);
        using var client = factory.CreateClient();

        using var json = JsonDocument.Parse(await client.GetStringAsync($"/api/analyses/{id}/result"));
        var root = json.RootElement;
        Assert.Equal(id, root.GetProperty("analysisId").GetGuid());
        Assert.Equal("Completed", root.GetProperty("status").GetString());
        var summary = root.GetProperty("summary");
        Assert.Equal(2, summary.GetProperty("transactionCount").GetInt32());
        var total = Assert.Single(summary.GetProperty("currencyTotals").EnumerateArray());
        Assert.Equal("DKK", total.GetProperty("currency").GetString());
        Assert.Equal(1200, total.GetProperty("totalInMinor").GetInt64());
        Assert.Equal(300, total.GetProperty("totalOutMinor").GetInt64());
        var flag = Assert.Single(root.GetProperty("flags").EnumerateArray());
        Assert.Equal("RULE", flag.GetProperty("ruleId").GetString());
        Assert.Equal("Explanation", flag.GetProperty("explanation").GetString());
        Assert.Equal("Reason", flag.GetProperty("reason").GetString());
        Assert.Equal("High", flag.GetProperty("severity").GetString());
        Assert.Equal(transactionId, Assert.Single(flag.GetProperty("transactionIds").EnumerateArray()).GetGuid());
        Assert.False(flag.TryGetProperty("transactionReferences", out _));
        var category = Assert.Single(root.GetProperty("merchantCategories").EnumerateArray());
        Assert.Equal(transactionId, category.GetProperty("transactionId").GetGuid());
        Assert.Equal("6012", category.GetProperty("merchantCategoryCode").GetString());
        Assert.Equal("Ai", category.GetProperty("merchantLabelSource").GetString());
        Assert.Equal("Synthetic grocery merchant", category.GetProperty("explanation").GetString());
        Assert.False(root.TryGetProperty("rawProviderSessionJson", out _));
    }

    [Fact]
    public async Task MissingResult_ReturnsNotFoundForUnknownAndExistingAnalysis()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var existingId = Guid.NewGuid();
        await factory.AnalysisInputs.StoreAsync(new AnalysisInput(existingId, "provider", "session", "{}", DateTimeOffset.UtcNow, []));
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/analyses/{Guid.NewGuid()}/result")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/analyses/{existingId}/result")).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadFailure_ReturnsGenericProblem(bool invalidJson)
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.AnalysisResults.ReadFailure = invalidJson
            ? new JsonException("invalid stored result: secret-content")
            : new InvalidOperationException("database host and password: secret-content");
        using var client = factory.CreateClient();
        var response = await client.GetAsync($"/api/analyses/{Guid.NewGuid()}/result");
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("The analysis result could not be read", body);
        Assert.DoesNotContain("secret-content", body);
        Assert.DoesNotContain("database host", body);
    }

    [Fact]
    public async Task OutsideDevelopment_EndpointIsNotMapped()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production")).CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/analyses/{Guid.NewGuid()}/result")).StatusCode);
    }
}
