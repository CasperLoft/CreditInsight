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
    public async Task StoredResult_ReturnsThePublicModelWithStringEnumsAndReferences()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var id = Guid.NewGuid();
        await factory.AnalysisResults.StoreAsync(new TransactionAnalysisResult(id, AnalysisStatus.Completed,
            new AnalysisSummary(2, [new CurrencyTotal("DKK", 1200, 300)]),
            [new AnalysisFlag("RULE", "Explanation", "Reason", FlagSeverity.High, ["entry-1"],
                [new TransactionReference("account-1", "entry-1", 0, 1), new TransactionReference("account-1", null, 1, 0)])]), DateTimeOffset.UtcNow);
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
        Assert.Equal("entry-1", Assert.Single(flag.GetProperty("transactionIds").EnumerateArray()).GetString());
        var references = flag.GetProperty("transactionReferences");
        Assert.Equal("account-1", references[0].GetProperty("accountId").GetString());
        Assert.Equal("entry-1", references[0].GetProperty("entryReference").GetString());
        Assert.Equal(0, references[0].GetProperty("pageOrder").GetInt32());
        Assert.Equal(1, references[0].GetProperty("transactionIndex").GetInt32());
        Assert.Equal(JsonValueKind.Null, references[1].GetProperty("entryReference").ValueKind);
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
