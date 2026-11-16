using System.Net;
using System.Text.Json;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;
using Microsoft.AspNetCore.Hosting;
using static CreditInsight.Tests.OpenBankingEndpointsTests;

namespace CreditInsight.Tests;

public sealed class RawDataEndpointsTests
{
    private static readonly DateTimeOffset RetrievedAtUtc = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    // Formatting a re-serialization would change, so the tests show the stored text is served unchanged.
    private const string SessionJson = "{\"session_id\" : \"s-1\",\n  \"accounts\": [ {\"uid\":\"acc/1\"} ]}";
    private const string FirstPageJson = "{ \"transactions\": [ {\"text\":\"K\\u00f8b\"} ], \"continuation_key\":\"next\" }";
    private const string SecondPageJson = "{\"transactions\":[],\"emoji\":\"æøå 😀\"}";

    [Fact]
    public async Task Index_ListsTheSessionAndEveryPageWithLinks()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var input = await StoreAsync(factory);
        using var client = factory.CreateClient();

        using var document = JsonDocument.Parse(await client.GetStringAsync($"/dev/analyses/{input.AnalysisId}/raw"));
        var root = document.RootElement;

        Assert.Equal(input.AnalysisId, root.GetProperty("analysisId").GetGuid());
        Assert.Equal("Enable Banking", root.GetProperty("provider").GetString());
        Assert.Equal($"/dev/analyses/{input.AnalysisId}/raw/session", root.GetProperty("session").GetString());
        var account = Assert.Single(root.GetProperty("accounts").EnumerateArray());
        Assert.Equal("acc/1", account.GetProperty("accountId").GetString());
        Assert.Equal(
            [
                $"/dev/analyses/{input.AnalysisId}/raw/accounts/acc%2F1/pages/0",
                $"/dev/analyses/{input.AnalysisId}/raw/accounts/acc%2F1/pages/1"
            ],
            account.GetProperty("pages").EnumerateArray().Select(page => page.GetProperty("href").GetString()));
        // The index describes the responses; it does not contain them.
        Assert.DoesNotContain("transactions", root.GetRawText());
    }

    [Fact]
    public async Task SessionAndPages_AreServedExactlyAsStored()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var input = await StoreAsync(factory);
        using var client = factory.CreateClient();
        var basePath = $"/dev/analyses/{input.AnalysisId}/raw";

        var session = await client.GetAsync($"{basePath}/session");

        Assert.Equal("application/json", session.Content.Headers.ContentType!.MediaType);
        Assert.Equal(SessionJson, await session.Content.ReadAsStringAsync());
        // Every link in the index resolves to its page.
        Assert.Equal(FirstPageJson, await client.GetStringAsync($"{basePath}/accounts/acc%2F1/pages/0"));
        Assert.Equal(SecondPageJson, await client.GetStringAsync($"{basePath}/accounts/acc%2F1/pages/1"));
    }

    [Theory]
    [InlineData("/raw")]
    [InlineData("/raw/session")]
    [InlineData("/raw/accounts/acc%2F1/pages/0")]
    public async Task UnknownAnalysis_ReturnsNotFound(string path)
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/dev/analyses/{Guid.NewGuid()}{path}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UnknownPage_ReturnsNotFound()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var input = await StoreAsync(factory);
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/dev/analyses/{input.AnalysisId}/raw/accounts/acc%2F1/pages/2");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RawDataThatFailsItsIntegrityCheck_IsNotServed()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var input = await StoreAsync(factory);
        factory.AnalysisInputs.ReadFailure = new AnalysisInputPersistenceException(
            "The analysis input could not be read. Its raw data was changed after it was stored.",
            new Exception("account=secret-account"));
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/dev/analyses/{input.AnalysisId}/raw/session");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("changed after it was stored", body);
        Assert.DoesNotContain("session_id", body);
        Assert.DoesNotContain("secret-account", body);
    }

    [Fact]
    public async Task OutsideDevelopment_TheEndpointsDoNotExist()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        var input = await StoreAsync(factory);
        using var client = factory
            .WithWebHostBuilder(builder => builder.UseEnvironment("Production"))
            .CreateClient();

        var response = await client.GetAsync($"/dev/analyses/{input.AnalysisId}/raw/session");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task OpenApiDocument_DescribesEveryRawDataEndpoint()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();

        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var paths = document.RootElement.GetProperty("paths");

        foreach (var path in new[]
                 {
                     "/dev/analyses/{analysisId}/raw",
                     "/dev/analyses/{analysisId}/raw/session",
                     "/dev/analyses/{analysisId}/raw/accounts/{accountId}/pages/{pageOrder}"
                 })
        {
            Assert.True(paths.TryGetProperty(path, out var item), $"OpenAPI document has no {path}");
            var get = item.GetProperty("get");
            Assert.False(string.IsNullOrWhiteSpace(get.GetProperty("summary").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(get.GetProperty("description").GetString()));
            var responses = get.GetProperty("responses");
            Assert.True(responses.TryGetProperty("200", out _));
            Assert.True(responses.TryGetProperty("404", out _));
            Assert.True(responses.TryGetProperty("500", out _));
        }
    }

    private static async Task<AnalysisInput> StoreAsync(OpenBankingWebApplicationFactory factory)
    {
        var input = new AnalysisInput(
            Guid.NewGuid(),
            "Enable Banking",
            "s-1",
            SessionJson,
            RetrievedAtUtc,
            [
                new RawProviderResponsePage("acc/1", 0, FirstPageJson, RetrievedAtUtc),
                new RawProviderResponsePage("acc/1", 1, SecondPageJson, RetrievedAtUtc.AddSeconds(1))
            ]);
        await factory.AnalysisInputs.StoreAsync(input);
        return input;
    }
}
