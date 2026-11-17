using System.Net;
using System.Text.Json;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CreditInsight.Tests;

/// <summary>
/// Runs the callback through the real API pipeline, with fakes for Enable Banking, the database and the analyser.
/// Each test gets its own factory, so fake state never leaks between tests.
/// </summary>
public sealed class OpenBankingEndpointsTests
{
    private const string SessionJson = "{\"session_id\":\"session-1\",\"accounts\":[{\"uid\":\"account-1\"}]}";
    private const string FirstPageJson = "{\"transactions\":[{\"id\":\"one\"}],\"continuation_key\":\"next\"}";
    private const string SecondPageJson = "{\"transactions\":[{\"id\":\"two\"}]}";

    [Fact]
    public async Task Callback_StoresRawDataBeforeAnalysingAndStoresResultBeforeReturningIt()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var authorization = await client.GetAsync("/api/open-banking/authorizations?country=DK&aspspName=Demo%20Bank");

        Assert.Equal(HttpStatusCode.Redirect, authorization.StatusCode);
        Assert.Equal("https://auth.example/continue", authorization.Headers.Location!.ToString());

        var callback = await client.GetAsync($"/api/open-banking/callback?code=code&state={factory.Provider.State}");
        callback.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await callback.Content.ReadAsStringAsync());
        var body = document.RootElement;

        // One analysis ID connects the response, the stored raw data and the analysis request.
        var analysisId = Guid.Parse(body.GetProperty("analysisId").GetString()!);
        var stored = await factory.AnalysisInputs.GetAsync(analysisId);
        Assert.NotNull(stored);
        Assert.Equal(SessionJson, stored.RawProviderSessionJson);
        Assert.Collection(stored.RawProviderResponsePages,
            page => Assert.Equal(("account-1", 0, FirstPageJson), (page.AccountId, page.PageOrder, page.RawJson)),
            page => Assert.Equal(("account-1", 1, SecondPageJson), (page.AccountId, page.PageOrder, page.RawJson)));
        Assert.Same(stored, factory.Analyser.Received);
        Assert.Equal(["store", "analyse", "store-result"], factory.CallOrder);
        Assert.Same(factory.Analyser.Returned, await factory.AnalysisResults.GetAsync(analysisId));

        Assert.Equal("Completed", body.GetProperty("status").GetString());
        Assert.Equal(2, body.GetProperty("summary").GetProperty("transactionCount").GetInt32());
        var flag = Assert.Single(body.GetProperty("flags").EnumerateArray());
        Assert.Equal("TEST_RULE", flag.GetProperty("ruleId").GetString());
        Assert.Equal("Raised by the fake analyser.", flag.GetProperty("explanation").GetString());
        Assert.Equal("Matched the test indicator.", flag.GetProperty("reason").GetString());
        Assert.Equal("Medium", flag.GetProperty("severity").GetString());
        Assert.Equal("one", Assert.Single(flag.GetProperty("transactionIds").EnumerateArray()).GetString());
        Assert.Collection(flag.GetProperty("transactionReferences").EnumerateArray(),
            reference => Assert.Equal("one", reference.GetProperty("entryReference").GetString()),
            reference =>
            {
                Assert.Equal(JsonValueKind.Null, reference.GetProperty("entryReference").ValueKind);
                Assert.Equal("account-1", reference.GetProperty("accountId").GetString());
                Assert.Equal(1, reference.GetProperty("pageOrder").GetInt32());
                Assert.Equal(0, reference.GetProperty("transactionIndex").GetInt32());
            });

        // Raw provider data is stored, not echoed back.
        Assert.False(body.TryGetProperty("session", out _));
        Assert.False(body.TryGetProperty("accounts", out _));
    }

    [Theory]
    [InlineData(TransactionAnalysisFailure.Unavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData(TransactionAnalysisFailure.TimedOut, HttpStatusCode.GatewayTimeout)]
    [InlineData(TransactionAnalysisFailure.Rejected, HttpStatusCode.BadGateway)]
    public async Task Callback_WhenAnalysisFails_ReturnsSafeProblemWithStoredAnalysisId(
        TransactionAnalysisFailure failure,
        HttpStatusCode expectedStatus)
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.Analyser.Failure = new TransactionAnalysisException(
            failure, "The analysis service failed.", new Exception("analyser detail quoting raw provider data"));

        var (status, body, problem) = await CompleteAuthorizationAsync(factory);

        Assert.Equal(expectedStatus, status);
        Assert.DoesNotContain("analyser detail", body);
        var analysisId = Guid.Parse(problem.GetProperty("analysisId").GetString()!);
        Assert.True(problem.GetProperty("inputStored").GetBoolean());
        Assert.NotNull(await factory.AnalysisInputs.GetAsync(analysisId));
    }

    [Fact]
    public async Task Callback_WhenProviderFails_ReturnsBadGatewayAndStoresNothing()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.Provider.TransactionsFailure = new EnableBankingApiException(HttpStatusCode.InternalServerError);

        var (status, _, problem) = await CompleteAuthorizationAsync(factory);

        Assert.Equal(HttpStatusCode.BadGateway, status);
        Assert.True(Guid.TryParse(problem.GetProperty("analysisId").GetString(), out _));
        Assert.False(problem.GetProperty("inputStored").GetBoolean());
        Assert.Empty(factory.CallOrder);
    }

    [Fact]
    public async Task Callback_WhenStorageFails_ReturnsServiceUnavailableAndDoesNotAnalyse()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.AnalysisInputs.Failure = new AnalysisInputPersistenceException(
            "The analysis input could not be stored.", new Exception("Server=db-host;Password=secret"));

        var (status, body, problem) = await CompleteAuthorizationAsync(factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.DoesNotContain("db-host", body);
        Assert.False(problem.GetProperty("inputStored").GetBoolean());
        Assert.Null(factory.Analyser.Received);
    }

    [Fact]
    public async Task Callback_WhenResultStorageFails_ReturnsServiceUnavailableWithStoredInput()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.AnalysisResults.Failure = new AnalysisResultPersistenceException(
            "The analysis result could not be stored.", new Exception("Server=db-host;Password=secret"));

        var (status, body, problem) = await CompleteAuthorizationAsync(factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.DoesNotContain("db-host", body);
        // A result that was not stored is not returned.
        Assert.False(problem.TryGetProperty("flags", out _));
        var analysisId = Guid.Parse(problem.GetProperty("analysisId").GetString()!);
        Assert.True(problem.GetProperty("inputStored").GetBoolean());
        Assert.NotNull(await factory.AnalysisInputs.GetAsync(analysisId));
        Assert.Equal(["store", "analyse"], factory.CallOrder);
    }

    [Fact]
    public async Task CallbackWithUnknownState_ReturnsBadRequest()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/open-banking/callback?code=code&state=unknown");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<(HttpStatusCode Status, string Body, JsonElement Json)> CompleteAuthorizationAsync(
        OpenBankingWebApplicationFactory factory)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await client.GetAsync("/api/open-banking/authorizations?country=DK&aspspName=Demo%20Bank");
        var response = await client.GetAsync($"/api/open-banking/callback?code=code&state={factory.Provider.State}");
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        return (response.StatusCode, body, document.RootElement.Clone());
    }

    public sealed class OpenBankingWebApplicationFactory : WebApplicationFactory<Program>
    {
        public List<string> CallOrder { get; } = [];
        public FakeEnableBankingClient Provider { get; } = new();
        public InMemoryAnalysisInputRepository AnalysisInputs { get; }
        public FakeTransactionAnalysisClient Analyser { get; }
        public InMemoryAnalysisResultRepository AnalysisResults { get; }

        public OpenBankingWebApplicationFactory()
        {
            AnalysisInputs = new InMemoryAnalysisInputRepository(CallOrder);
            Analyser = new FakeTransactionAnalysisClient(CallOrder);
            AnalysisResults = new InMemoryAnalysisResultRepository(CallOrder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("EnableBanking:ApplicationId", "test-application");
            // Startup loads the signing key eagerly, so it must be a real RSA key.
            using var rsa = System.Security.Cryptography.RSA.Create(2048);
            builder.UseSetting("EnableBanking:PrivateKeyPem", rsa.ExportPkcs8PrivateKeyPem());
            builder.UseSetting("EnableBanking:CallbackUrl", "https://localhost:7118/api/open-banking/callback");
            builder.UseSetting("ConnectionStrings:CreditInsight", "Server=localhost;Database=CreditInsight;Integrated Security=True");
            // These tests have no blob storage; the cleanup is covered by RawDataOrphanCleanerTests.
            builder.UseSetting("RawDataOrphanCleanup:Enabled", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEnableBankingApiClient>();
                services.AddSingleton<IEnableBankingApiClient>(Provider);
                services.RemoveAll<IAnalysisInputRepository>();
                services.AddSingleton<IAnalysisInputRepository>(AnalysisInputs);
                services.RemoveAll<ITransactionAnalysisClient>();
                services.AddSingleton<ITransactionAnalysisClient>(Analyser);
                services.RemoveAll<IAnalysisResultRepository>();
                services.AddSingleton<IAnalysisResultRepository>(AnalysisResults);
            });
        }
    }

    public sealed class InMemoryAnalysisInputRepository(List<string> callOrder) : IAnalysisInputRepository
    {
        private readonly Dictionary<Guid, AnalysisInput> _analysisInputs = [];

        public Exception? Failure { get; set; }

        public Task StoreAsync(AnalysisInput analysisInput, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                return Task.FromException(Failure);
            }

            _analysisInputs.Add(analysisInput.AnalysisId, analysisInput);
            callOrder.Add("store");
            return Task.CompletedTask;
        }

        public Exception? ReadFailure { get; set; }

        public Task<AnalysisInput?> GetAsync(Guid analysisId, CancellationToken cancellationToken = default) =>
            ReadFailure is not null
                ? Task.FromException<AnalysisInput?>(ReadFailure)
                : Task.FromResult(_analysisInputs.GetValueOrDefault(analysisId));
    }

    public sealed class InMemoryAnalysisResultRepository(List<string> callOrder) : IAnalysisResultRepository
    {
        private readonly Dictionary<Guid, TransactionAnalysisResult> _results = [];

        public Exception? Failure { get; set; }

        public Task StoreAsync(TransactionAnalysisResult result, DateTimeOffset analysedAtUtc, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                return Task.FromException(Failure);
            }

            _results.Add(result.AnalysisId, result);
            callOrder.Add("store-result");
            return Task.CompletedTask;
        }

        public Exception? ReadFailure { get; set; }

        public Task<TransactionAnalysisResult?> GetAsync(Guid analysisId, CancellationToken cancellationToken = default) =>
            ReadFailure is not null
                ? Task.FromException<TransactionAnalysisResult?>(ReadFailure)
                : Task.FromResult(_results.GetValueOrDefault(analysisId));
    }

    public sealed class FakeTransactionAnalysisClient(List<string> callOrder) : ITransactionAnalysisClient
    {
        public AnalysisInput? Received { get; private set; }
        public TransactionAnalysisResult? Returned { get; private set; }
        public TransactionAnalysisException? Failure { get; set; }

        public Task<TransactionAnalysisResult> AnalyseAsync(
            AnalysisInput input,
            CancellationToken cancellationToken = default)
        {
            Received = input;
            callOrder.Add("analyse");
            if (Failure is not null)
            {
                return Task.FromException<TransactionAnalysisResult>(Failure);
            }

            Returned = new TransactionAnalysisResult(
                input.AnalysisId,
                AnalysisStatus.Completed,
                new AnalysisSummary(2, [new CurrencyTotal("DKK", 1_000, 250)]),
                [
                    new AnalysisFlag(
                        "TEST_RULE",
                        "Raised by the fake analyser.",
                        "Matched the test indicator.",
                        FlagSeverity.Medium,
                        ["one"],
                        [
                            new TransactionReference("account-1", "one", 0, 0),
                            new TransactionReference("account-1", null, 1, 0)
                        ])
                ]);
            return Task.FromResult(Returned);
        }
    }

    public sealed class FakeEnableBankingClient : IEnableBankingApiClient
    {
        public string? State { get; private set; }
        public EnableBankingApiException? TransactionsFailure { get; set; }

        public Task<JsonElement> GetApplicationAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Json("{}"));

        public Task<Uri> StartAuthorizationAsync(string country, string aspspName, string state, CancellationToken cancellationToken = default)
        {
            State = state;
            return Task.FromResult(new Uri("https://auth.example/continue"));
        }

        public Task<JsonElement> CreateSessionAsync(string authorizationCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(Json(SessionJson));

        // Two pages per account, linked by a continuation key.
        public Task<JsonElement> GetTransactionsAsync(string accountId, DateOnly dateFrom, DateOnly dateTo, string? continuationKey = null, CancellationToken cancellationToken = default) =>
            TransactionsFailure is not null
                ? Task.FromException<JsonElement>(TransactionsFailure)
                : Task.FromResult(Json(continuationKey is null ? FirstPageJson : SecondPageJson));

        private static JsonElement Json(string text)
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
    }
}
