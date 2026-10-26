using System.Text.Json;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CreditInsight.Tests;

public sealed class OpenBankingEndpointsTests : IClassFixture<OpenBankingWebApplicationFactory>
{
    private readonly OpenBankingWebApplicationFactory _factory;

    public OpenBankingEndpointsTests(OpenBankingWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task AuthorizationAndCallback_ReturnRawSessionAndEveryTransactionPage()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var authorization = await client.GetAsync("/api/open-banking/authorizations?country=DK&aspspName=Demo%20Bank");

        Assert.Equal(System.Net.HttpStatusCode.Redirect, authorization.StatusCode);
        Assert.Equal("https://auth.example/continue", authorization.Headers.Location!.ToString());

        var callback = await client.GetAsync($"/api/open-banking/callback?code=code&state={_factory.Provider.State}");
        callback.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await callback.Content.ReadAsStringAsync());

        Assert.Equal("session-1", document.RootElement.GetProperty("session").GetProperty("session_id").GetString());
        Assert.True(document.RootElement.TryGetProperty("analysisId", out var analysisId));
        Assert.True(Guid.TryParse(analysisId.GetString(), out var persistedAnalysisId));
        var pages = document.RootElement.GetProperty("accounts")[0].GetProperty("rawProviderResponsePages");
        Assert.Equal(2, pages.GetArrayLength());

        var stored = await _factory.AnalysisInputs.GetAsync(persistedAnalysisId);
        Assert.NotNull(stored);
        Assert.Equal("{\"session_id\":\"session-1\",\"accounts\":[{\"uid\":\"account-1\"}]}", stored.RawProviderSessionJson);
        Assert.Collection(stored.RawProviderResponsePages,
            page => Assert.Equal(("account-1", 0, "{\"transactions\":[{\"id\":\"one\"}],\"continuation_key\":\"next\"}"), (page.AccountId, page.PageOrder, page.RawJson)),
            page => Assert.Equal(("account-1", 1, "{\"transactions\":[{\"id\":\"two\"}]}"), (page.AccountId, page.PageOrder, page.RawJson)));
    }

    [Fact]
    public async Task CallbackWithUnknownState_ReturnsBadRequest()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/open-banking/callback?code=code&state=unknown");

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }
}

public sealed class OpenBankingWebApplicationFactory : WebApplicationFactory<Program>
{
    public FakeEnableBankingClient Provider { get; } = new();
    public InMemoryAnalysisInputRepository AnalysisInputs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("EnableBanking:ApplicationId", "test-application");
        // Startup loads the signing key eagerly, so it must be a real RSA key.
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        builder.UseSetting("EnableBanking:PrivateKeyPem", rsa.ExportPkcs8PrivateKeyPem());
        builder.UseSetting("EnableBanking:CallbackUrl", "https://localhost:7118/api/open-banking/callback");
        builder.UseSetting("ConnectionStrings:CreditInsight", "Server=localhost;Database=CreditInsight;Integrated Security=True");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEnableBankingApiClient>();
            services.AddSingleton<IEnableBankingApiClient>(Provider);
            services.RemoveAll<IAnalysisInputRepository>();
            services.AddSingleton<IAnalysisInputRepository>(AnalysisInputs);
        });
    }
}

public sealed class InMemoryAnalysisInputRepository : IAnalysisInputRepository
{
    private readonly Dictionary<Guid, AnalysisInput> _analysisInputs = [];

    public Task StoreAsync(AnalysisInput analysisInput, CancellationToken cancellationToken = default)
    {
        _analysisInputs.Add(analysisInput.AnalysisId, analysisInput);
        return Task.CompletedTask;
    }

    public Task<AnalysisInput?> GetAsync(Guid analysisId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_analysisInputs.GetValueOrDefault(analysisId));
}

public sealed class FakeEnableBankingClient : IEnableBankingApiClient
{
    public string? State { get; private set; }
    private int _accountOnePage;

    public Task<JsonElement> GetApplicationAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Json("{}"));

    public Task<Uri> StartAuthorizationAsync(string country, string aspspName, string state, CancellationToken cancellationToken = default)
    {
        State = state;
        return Task.FromResult(new Uri("https://auth.example/continue"));
    }

    public Task<JsonElement> CreateSessionAsync(string authorizationCode, CancellationToken cancellationToken = default) =>
        Task.FromResult(Json("{\"session_id\":\"session-1\",\"accounts\":[{\"uid\":\"account-1\"}]}"));

    public Task<JsonElement> GetTransactionsAsync(string accountId, DateOnly dateFrom, DateOnly dateTo, string? continuationKey = null, CancellationToken cancellationToken = default)
    {
        _accountOnePage++;
        return Task.FromResult(_accountOnePage == 1
            ? Json("{\"transactions\":[{\"id\":\"one\"}],\"continuation_key\":\"next\"}")
            : Json("{\"transactions\":[{\"id\":\"two\"}]}") );
    }

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}
