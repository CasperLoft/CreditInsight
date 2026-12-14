using System.Net;
using System.Text.Json;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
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
        var finished = new AnalysisOverview(Guid.NewGuid(), "Enable Banking", "Sofie Nielsen", DateTimeOffset.UnixEpoch.AddDays(2), 12,
            AnalysisStatus.Completed, DateTimeOffset.UnixEpoch.AddDays(3));
        var pending = new AnalysisOverview(Guid.NewGuid(), "Enable Banking", null, DateTimeOffset.UnixEpoch, 0, null, null);
        factory.Catalog.Analyses.AddRange([finished, pending]);
        using var client = factory.CreateClient();

        using var json = JsonDocument.Parse(await client.GetStringAsync("/api/analyses"));

        Assert.Equal(50, factory.Catalog.RequestedTake);
        var items = json.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal(finished.AnalysisId, items[0].GetProperty("analysisId").GetGuid());
        Assert.Equal("Enable Banking", items[0].GetProperty("providerName").GetString());
        Assert.Equal("Sofie Nielsen", items[0].GetProperty("accountHolderName").GetString());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("accountHolderName").ValueKind);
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
    public async Task Details_ReturnsStoredTransactionsWithStringDirection()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var analysisId = Guid.NewGuid();
        var transaction = new Transaction(Guid.NewGuid(), "account-1", "ref-1", 12345, "DKK", TransactionDirection.Debit,
            new DateOnly(2026, 10, 2), null, null, "Shop", ["Line one", "Line two"], "5411",
            new TransactionProvenance("account-1", 1, 4));
        await factory.Transactions.StoreAsync(analysisId, [transaction]);
        using var client = factory.CreateClient();

        using var json = JsonDocument.Parse(await client.GetStringAsync($"/api/analyses/{analysisId}/details"));

        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("result").ValueKind);
        Assert.Empty(json.RootElement.GetProperty("claudeCalls").EnumerateArray());
        var item = Assert.Single(json.RootElement.GetProperty("transactions").EnumerateArray());
        Assert.Equal(transaction.TransactionId, item.GetProperty("transactionId").GetGuid());
        Assert.Equal(12345, item.GetProperty("amountMinor").GetInt64());
        Assert.Equal("Debit", item.GetProperty("direction").GetString());
        Assert.Equal("2026-10-02", item.GetProperty("bookingDate").GetString());
        Assert.Equal("Shop", item.GetProperty("counterparty").GetString());
        Assert.Equal(2, item.GetProperty("remittanceInformation").GetArrayLength());
        Assert.Equal(4, item.GetProperty("provenance").GetProperty("index").GetInt32());
    }

    [Fact]
    public async Task Details_UnknownAnalysis_ReturnsNotFound()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/analyses/{Guid.NewGuid()}/details")).StatusCode);
    }

    [Fact]
    public async Task Details_ReadFailure_ReturnsGenericProblem()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.Transactions.ReadFailure = new InvalidOperationException("database host: secret-content");
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/analyses/{Guid.NewGuid()}/details");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("The analysis details could not be read", body);
        Assert.DoesNotContain("secret-content", body);
    }

    [Fact]
    public async Task Delete_RemovesTheAnalysisAndReturnsNoContent()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var analysisId = Guid.NewGuid();
        await factory.AnalysisInputs.StoreAsync(new AnalysisInput(analysisId, "provider", "session", "{}", DateTimeOffset.UtcNow, []));
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/analyses/{analysisId}")).StatusCode);
        Assert.Null(await factory.AnalysisInputs.GetAsync(analysisId));
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/analyses/{analysisId}")).StatusCode);
    }

    [Fact]
    public async Task Delete_Failure_ReturnsGenericProblem()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.AnalysisInputs.DeleteFailure = new AnalysisInputPersistenceException("storage secret-content", new Exception());
        using var client = factory.CreateClient();

        var response = await client.DeleteAsync($"/api/analyses/{Guid.NewGuid()}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("The analysis could not be fully deleted", body);
        Assert.DoesNotContain("secret-content", body);
    }

    [Fact]
    public async Task OutsideDevelopment_DeleteIsNotMapped()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var analysisId = Guid.NewGuid();
        await factory.AnalysisInputs.StoreAsync(new AnalysisInput(analysisId, "provider", "session", "{}", DateTimeOffset.UtcNow, []));
        using var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production")).CreateClient();

        Assert.NotEqual(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/analyses/{analysisId}")).StatusCode);
        Assert.NotNull(await factory.AnalysisInputs.GetAsync(analysisId));
    }

    [Theory]
    [InlineData("/api/analyses")]
    [InlineData("/api/analyses/3f2b8c1e-1111-4222-8333-444444444444/details")]
    public async Task OutsideDevelopment_EndpointsAreNotMapped(string path)
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production")).CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
    }
}
