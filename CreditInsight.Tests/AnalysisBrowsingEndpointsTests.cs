using System.Net;
using System.Text.Json;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.Transactions;
using Microsoft.AspNetCore.Hosting;
using static CreditInsight.Tests.OpenBankingEndpointsTests;

namespace CreditInsight.Tests;

public sealed class AnalysisBrowsingEndpointsTests
{
    [Fact]
    public async Task List_ReturnsOverviewsWithStringStatusAndDefaultTake()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var finished = new AnalysisOverview(Guid.NewGuid(), "Enable Banking", DateTimeOffset.UnixEpoch.AddDays(2), 12,
            AnalysisStatus.Completed, DateTimeOffset.UnixEpoch.AddDays(3));
        var pending = new AnalysisOverview(Guid.NewGuid(), "Enable Banking", DateTimeOffset.UnixEpoch, 0, null, null);
        factory.Catalog.Analyses.AddRange([finished, pending]);
        using var client = factory.CreateClient();

        using var json = JsonDocument.Parse(await client.GetStringAsync("/api/analyses"));

        Assert.Equal(50, factory.Catalog.RequestedTake);
        var items = json.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal(finished.AnalysisId, items[0].GetProperty("analysisId").GetGuid());
        Assert.Equal("Enable Banking", items[0].GetProperty("providerName").GetString());
        Assert.Equal(12, items[0].GetProperty("transactionCount").GetInt32());
        Assert.Equal("Completed", items[0].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("status").ValueKind);
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("analysedAtUtc").ValueKind);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("201")]
    public async Task List_RejectsTakeOutOfRange(string take)
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/analyses?take={take}")).StatusCode);
        Assert.Null(factory.Catalog.RequestedTake);
    }

    [Fact]
    public async Task List_ReadFailure_ReturnsGenericProblem()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.Catalog.ReadFailure = new InvalidOperationException("database host: secret-content");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/analyses");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("The analyses could not be listed", body);
        Assert.DoesNotContain("secret-content", body);
    }

    [Fact]
    public async Task Transactions_ReturnsStoredTransactionsWithStringDirection()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var analysisId = Guid.NewGuid();
        var transaction = new Transaction(Guid.NewGuid(), "account-1", "ref-1", 12345, "DKK", TransactionDirection.Debit,
            new DateOnly(2026, 10, 2), null, null, "Shop", ["Line one", "Line two"], "5411",
            new TransactionProvenance("account-1", 1, 4));
        await factory.Transactions.StoreAsync(analysisId, [transaction]);
        using var client = factory.CreateClient();

        using var json = JsonDocument.Parse(await client.GetStringAsync($"/api/analyses/{analysisId}/transactions"));

        var item = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(transaction.TransactionId, item.GetProperty("transactionId").GetGuid());
        Assert.Equal(12345, item.GetProperty("amountMinor").GetInt64());
        Assert.Equal("Debit", item.GetProperty("direction").GetString());
        Assert.Equal("2026-10-02", item.GetProperty("bookingDate").GetString());
        Assert.Equal("Shop", item.GetProperty("counterparty").GetString());
        Assert.Equal(2, item.GetProperty("remittanceInformation").GetArrayLength());
        Assert.Equal(4, item.GetProperty("provenance").GetProperty("index").GetInt32());
    }

    [Fact]
    public async Task Transactions_UnknownAnalysis_ReturnsNotFound()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/analyses/{Guid.NewGuid()}/transactions")).StatusCode);
    }

    [Fact]
    public async Task Transactions_ReadFailure_ReturnsGenericProblem()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.Transactions.ReadFailure = new InvalidOperationException("database host: secret-content");
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/analyses/{Guid.NewGuid()}/transactions");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("The transactions could not be read", body);
        Assert.DoesNotContain("secret-content", body);
    }

    [Theory]
    [InlineData("/api/analyses")]
    [InlineData("/api/analyses/3f2b8c1e-1111-4222-8333-444444444444/transactions")]
    public async Task OutsideDevelopment_EndpointsAreNotMapped(string path)
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production")).CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
    }
}
