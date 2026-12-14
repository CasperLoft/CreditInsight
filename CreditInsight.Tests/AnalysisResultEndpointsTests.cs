using System.Net;
using System.Text.Json;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Application.Transactions;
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
    public async Task Details_ReturnResultTransactionsAndStructuredClaudeCallsAndRemainDevelopmentOnly()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var id = Guid.NewGuid();
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var transactions = new[] { firstId, secondId }.Select(transactionId => new Transaction(transactionId,
            "account", null, 9900, "DKK", TransactionDirection.Debit, new DateOnly(2026, 12, 1), null, null,
            "Spotify", ["Spotify payment"], null, new TransactionProvenance("account", 0, 0))).ToList();
        await factory.Transactions.StoreAsync(id, transactions);
        var output = JsonSerializer.Serialize(new { results = new[] { new { id = 3, label = "DIGITAL_MEDIA", confidence = "high",
            explanation = "Media service", category = "SUBSCRIPTION", category_confidence = "low", category_explanation = "Could recur" } } });
        var body = JsonSerializer.Serialize(new { content = new object[] { new { type = "thinking" }, new { type = "text", text = output } } });
        var inputs = new[] { new ClaudeInputDecision(3, [firstId.ToString(), secondId.ToString()], "accepted", "rejected_low_confidence") };
        var calls = new[] {
            new ClaudeCallDiagnostic("2026-01-01T00:00:00Z", "model", "v1", 1, 200, "", 42, null, "{\"model\":\"test-model\"}", body, inputs),
            new ClaudeCallDiagnostic("2026-01-01T00:00:01Z", "model", "v1", 2, 429, "provider_error", null, null, "private request", "private response", inputs),
            new ClaudeCallDiagnostic("2026-01-01T00:00:02Z", "model", "v1", 3, 200, "", null, null, "", "bad json", inputs)
        };
        await factory.AnalysisResults.StoreAsync(new TransactionAnalysisResult(id, AnalysisStatus.Completed,
            new AnalysisSummary(0, [], null), []) { ClaudeCalls = calls }, DateTimeOffset.UtcNow);
        using var client = factory.CreateClient();
        var text = await client.GetStringAsync($"/api/analyses/{id}/details");
        using var json = JsonDocument.Parse(text);
        Assert.Equal(id, json.RootElement.GetProperty("analysisId").GetGuid());
        Assert.Equal("Completed", json.RootElement.GetProperty("result").GetProperty("status").GetString());
        Assert.False(json.RootElement.GetProperty("result").TryGetProperty("claudeCalls", out _));
        Assert.Equal(2, json.RootElement.GetProperty("transactions").GetArrayLength());
        var batches = json.RootElement.GetProperty("claudeCalls");
        var mapped = batches[0].GetProperty("transactions");
        Assert.Equal(2, mapped.GetArrayLength());
        Assert.Equal(firstId, mapped[0].GetProperty("transactionId").GetGuid());
        Assert.Equal("Spotify", mapped[0].GetProperty("counterparty").GetString());
        Assert.Equal("Spotify payment", mapped[0].GetProperty("description").GetString());
        Assert.Equal(9900, mapped[0].GetProperty("amountMinor").GetInt64());
        Assert.Equal("Debit", mapped[0].GetProperty("direction").GetString());
        Assert.Equal("DIGITAL_MEDIA", mapped[0].GetProperty("merchant").GetProperty("suggestion").GetString());
        Assert.Equal("rejected_low_confidence", mapped[1].GetProperty("category").GetProperty("decision").GetString());
        Assert.Equal("SUBSCRIPTION", mapped[1].GetProperty("category").GetProperty("suggestion").GetString());
        Assert.Equal("provider_error", batches[1].GetProperty("failureType").GetString());
        Assert.Equal(JsonValueKind.Null, batches[1].GetProperty("transactions")[0].GetProperty("merchant").GetProperty("suggestion").ValueKind);
        Assert.Equal(JsonValueKind.Null, batches[2].GetProperty("transactions")[0].GetProperty("merchant").GetProperty("suggestion").ValueKind);
        var raw = batches[0].GetProperty("raw");
        Assert.Equal("raw", batches[0].EnumerateObject().Last().Name);
        Assert.Equal("test-model", raw.GetProperty("request").GetProperty("model").GetString());
        Assert.Equal(JsonValueKind.Array, raw.GetProperty("response").GetProperty("content").ValueKind);
        Assert.Equal("private request", batches[1].GetProperty("raw").GetProperty("request").GetString());
        Assert.Equal("private response", batches[1].GetProperty("raw").GetProperty("response").GetString());
        Assert.Equal(JsonValueKind.Null, batches[2].GetProperty("raw").GetProperty("request").ValueKind);
        Assert.Equal("bad json", batches[2].GetProperty("raw").GetProperty("response").GetString());
        Assert.DoesNotContain("Spotify payment", await client.GetStringAsync($"/api/analyses/{id}/result"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/analyses/{Guid.NewGuid()}/details")).StatusCode);
        using var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production")).CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await production.GetAsync($"/api/analyses/{id}/details")).StatusCode);
    }

    [Fact]
    public async Task Details_EmptyClaudeCallsAndMissingTransactionsRemainReadable()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var id = Guid.NewGuid();
        var missing = Guid.NewGuid();
        var call = new ClaudeCallDiagnostic("", "", "", 0, null, "timeout", null, null, "", "",
            [new ClaudeInputDecision(0, [missing.ToString()], "unavailable", "unavailable")]);
        await factory.AnalysisResults.StoreAsync(new TransactionAnalysisResult(id, AnalysisStatus.Completed,
            new AnalysisSummary(0, [], null), []) { ClaudeCalls = [call] }, DateTimeOffset.UtcNow);
        var emptyId = Guid.NewGuid();
        await factory.AnalysisResults.StoreAsync(new TransactionAnalysisResult(emptyId, AnalysisStatus.Completed,
            new AnalysisSummary(0, [], null), []), DateTimeOffset.UtcNow);
        using var client = factory.CreateClient();
        using var json = JsonDocument.Parse(await client.GetStringAsync($"/api/analyses/{id}/details"));
        Assert.Empty(json.RootElement.GetProperty("transactions").EnumerateArray());
        var transaction = json.RootElement.GetProperty("claudeCalls")[0].GetProperty("transactions")[0];
        Assert.Equal(missing, transaction.GetProperty("transactionId").GetGuid());
        Assert.Equal(JsonValueKind.Null, transaction.GetProperty("counterparty").ValueKind);
        using var empty = JsonDocument.Parse(await client.GetStringAsync($"/api/analyses/{emptyId}/details"));
        Assert.Empty(empty.RootElement.GetProperty("claudeCalls").EnumerateArray());
    }

    [Fact]
    public async Task OutsideDevelopment_EndpointIsNotMapped()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production")).CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/analyses/{Guid.NewGuid()}/result")).StatusCode);
    }
}
