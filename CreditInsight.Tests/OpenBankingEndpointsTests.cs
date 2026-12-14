using System.Net;
using System.Text.Json;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Application.Transactions;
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
    private const string SessionJson =
        "{\"session_id\":\"session-1\",\"accounts\":[{\"uid\":\"account-1\",\"name\":\"MIKKEL HANSEN\"}]}";
    private const string FirstPageJson =
        "{\"transactions\":[{\"entry_reference\":\"one\",\"transaction_amount\":{\"amount\":\"10.00\",\"currency\":\"DKK\"},\"credit_debit_indicator\":\"DBIT\"}],\"continuation_key\":\"next\"}";
    private const string SecondPageJson =
        "{\"transactions\":[{\"transaction_amount\":{\"amount\":\"5.00\",\"currency\":\"DKK\"},\"credit_debit_indicator\":\"CRDT\"}]}";

    [Fact]
    public async Task Callback_StoresRawDataAndTransactionsBeforeAnalysingAndShowsAConfirmationPage()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var authorization = await client.GetAsync("/api/open-banking/authorizations?country=DK&aspspName=Demo%20Bank");

        Assert.Equal(HttpStatusCode.Redirect, authorization.StatusCode);
        Assert.Equal("https://auth.example/continue", authorization.Headers.Location!.ToString());

        var callback = await client.GetAsync($"/api/open-banking/callback?code=code&state={factory.Provider.State}");
        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);
        var page = await callback.Content.ReadAsStringAsync();

        // One analysis ID connects the stored raw data, the transactions, the analysis request and the result.
        var stored = Assert.Single(factory.AnalysisInputs.All);
        var analysisId = stored.AnalysisId;
        Assert.Equal(SessionJson, stored.RawProviderSessionJson);
        Assert.Collection(stored.RawProviderResponsePages,
            page => Assert.Equal(("account-1", 0, FirstPageJson), (page.AccountId, page.PageOrder, page.RawJson)),
            page => Assert.Equal(("account-1", 1, SecondPageJson), (page.AccountId, page.PageOrder, page.RawJson)));
        Assert.Equal(["store", "store-transactions", "analyse", "store-result"], factory.CallOrder);
        Assert.Same(factory.Analyser.Returned, await factory.AnalysisResults.GetAsync(analysisId));

        // The analyser gets the normalized transactions that were stored, and nothing of the provider JSON.
        var storedTransactions = Assert.Single(factory.Transactions.Stored);
        Assert.Equal(analysisId, storedTransactions.AnalysisId);
        Assert.Equal(factory.Analyser.ReceivedTransactions, storedTransactions.Transactions);
        Assert.Collection(factory.Analyser.ReceivedTransactions!,
            first =>
            {
                Assert.Equal(("account-1", "one", 1000L, TransactionDirection.Debit), (first.AccountId, first.EntryReference, first.AmountMinor, first.Direction));
                Assert.Equal(new TransactionProvenance("account-1", 0, 0), first.Provenance);
            },
            second =>
            {
                Assert.Equal(("account-1", null, 500L, TransactionDirection.Credit), (second.AccountId, second.EntryReference, second.AmountMinor, second.Direction));
                Assert.Equal(new TransactionProvenance("account-1", 1, 0), second.Provenance);
            });

        // The applicant sees a page greeting them by first name, with what happened and what comes next.
        Assert.Equal("text/html", callback.Content.Headers.ContentType!.MediaType);
        Assert.True(callback.Headers.CacheControl!.NoStore);
        Assert.Contains("default-src 'none'", callback.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("Tak, Mikkel", page);
        Assert.Contains("Bankoplysninger modtaget", page);
        Assert.Contains("90 dage", page);
        Assert.Contains("Det sker nu", page);

        // Neither the analysis nor the bank data is shown to the applicant.
        Assert.DoesNotContain("TEST_RULE", page);
        Assert.DoesNotContain(analysisId.ToString(), page);
        Assert.DoesNotContain("HANSEN", page);
        Assert.DoesNotContain("account-1", page);
    }

    [Fact]
    public async Task Callback_WhenReloaded_ShowsTheSamePageWithoutRunningAgain()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await client.GetAsync("/api/open-banking/authorizations?country=DK&aspspName=Demo%20Bank");
        var callbackUrl = $"/api/open-banking/callback?code=code&state={factory.Provider.State}";
        var first = await (await client.GetAsync(callbackUrl)).Content.ReadAsStringAsync();

        var reload = await client.GetAsync(callbackUrl);

        Assert.Equal(HttpStatusCode.OK, reload.StatusCode);
        Assert.Equal(first, await reload.Content.ReadAsStringAsync());
        Assert.Single(factory.AnalysisInputs.All);
        Assert.Equal(1, factory.Provider.SessionsCreated);
    }

    [Fact]
    public async Task Callback_WhenRequestedAgainWhileRunning_WaitsForTheFirstRun()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await client.GetAsync("/api/open-banking/authorizations?country=DK&aspspName=Demo%20Bank");
        var callbackUrl = $"/api/open-banking/callback?code=code&state={factory.Provider.State}";
        factory.Provider.SessionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = client.GetAsync(callbackUrl);
        await factory.Provider.SessionRequested.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var second = client.GetAsync(callbackUrl);
        factory.Provider.SessionGate.SetResult();
        var responses = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Contains("Tak, Mikkel", await responses[1].Content.ReadAsStringAsync());
        Assert.Single(factory.AnalysisInputs.All);
        Assert.Equal(1, factory.Provider.SessionsCreated);
    }

    [Fact]
    public async Task CallbackPage_InlineStyleMatchesItsContentSecurityPolicyHash()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/open-banking/callback?code=code&state=unknown");
        var page = await response.Content.ReadAsStringAsync();

        // A browser hashes the style's text after parsing, which turns CRLF into LF, so hash it the same way.
        var style = System.Text.RegularExpressions.Regex.Match(page, "<style>(.*?)</style>",
            System.Text.RegularExpressions.RegexOptions.Singleline).Groups[1].Value;
        var parsed = style.Replace("\r\n", "\n").Replace('\r', '\n');
        var hash = Convert.ToBase64String(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(parsed)));

        Assert.NotEmpty(style);
        Assert.Contains($"style-src 'sha256-{hash}'", response.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task Callback_WhenTheApplicantCancelsAtTheBank_ShowsThatNothingWasShared()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await client.GetAsync("/api/open-banking/authorizations?country=DK&aspspName=Demo%20Bank");

        var response = await client.GetAsync(
            $"/api/open-banking/callback?error=access_denied&state={factory.Provider.State}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Der er ikke delt nogen oplysninger", await response.Content.ReadAsStringAsync());
        Assert.Empty(factory.CallOrder);
    }

    [Theory]
    [InlineData(TransactionAnalysisFailure.Unavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData(TransactionAnalysisFailure.TimedOut, HttpStatusCode.GatewayTimeout)]
    [InlineData(TransactionAnalysisFailure.Rejected, HttpStatusCode.BadGateway)]
    public async Task Callback_WhenAnalysisFails_StillConfirmsTheStoredBankData(
        TransactionAnalysisFailure failure,
        HttpStatusCode expectedStatus)
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.Analyser.Failure = new TransactionAnalysisException(
            failure, "The analysis service failed.", new Exception("analyser detail quoting raw provider data"));

        var (status, body) = await CompleteAuthorizationAsync(factory);

        // The applicant's part is done once the data is stored; the status code still reports the failure.
        Assert.Equal(expectedStatus, status);
        Assert.DoesNotContain("analyser detail", body);
        Assert.Contains("Tak, Mikkel", body);
        Assert.Single(factory.AnalysisInputs.All);
    }

    [Fact]
    public async Task Callback_WhenProviderFails_ReturnsBadGatewayAndStoresNothing()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.Provider.TransactionsFailure = new EnableBankingApiException(HttpStatusCode.InternalServerError);

        var (status, body) = await CompleteAuthorizationAsync(factory);

        Assert.Equal(HttpStatusCode.BadGateway, status);
        Assert.Contains("Vi kunne ikke modtage dine oplysninger", body);
        Assert.Matches(@"Reference: <code>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}</code>", body);
        Assert.Empty(factory.CallOrder);
    }

    [Fact]
    public async Task Callback_WhenStorageFails_ReturnsServiceUnavailableAndDoesNotAnalyse()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.AnalysisInputs.Failure = new AnalysisInputPersistenceException(
            "The analysis input could not be stored.", new Exception("Server=db-host;Password=secret"));

        var (status, body) = await CompleteAuthorizationAsync(factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.DoesNotContain("db-host", body);
        Assert.Contains("Vi kunne ikke modtage dine oplysninger", body);
        Assert.Null(factory.Analyser.ReceivedTransactions);
    }

    [Fact]
    public async Task Callback_WhenResultStorageFails_ReturnsServiceUnavailableWithStoredInput()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.AnalysisResults.Failure = new AnalysisResultPersistenceException(
            "The analysis result could not be stored.", new Exception("Server=db-host;Password=secret"));

        var (status, body) = await CompleteAuthorizationAsync(factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.DoesNotContain("db-host", body);
        Assert.Contains("Bankoplysninger modtaget", body);
        Assert.Single(factory.AnalysisInputs.All);
        Assert.Equal(["store", "store-transactions", "analyse"], factory.CallOrder);
    }

    [Fact]
    public async Task Callback_WhenTransactionStorageFails_ReturnsServiceUnavailableAndDoesNotAnalyse()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.Transactions.Failure = new TransactionPersistenceException(
            "The transactions could not be stored.", new Exception("Server=db-host;Password=secret"));

        var (status, body) = await CompleteAuthorizationAsync(factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.DoesNotContain("db-host", body);
        Assert.Contains("Bankoplysninger modtaget", body);
        Assert.Single(factory.AnalysisInputs.All);
        Assert.Null(factory.Analyser.ReceivedTransactions);
    }

    [Fact]
    public async Task Callback_WhenProviderDataCannotBeNormalized_ReturnsBadGatewayWithoutAnalysing()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        factory.Provider.FirstPageOverride =
            "{\"transactions\":[{\"transaction_amount\":{\"amount\":\"secret\",\"currency\":\"DKK\"},\"credit_debit_indicator\":\"DBIT\"}]}";

        var (status, body) = await CompleteAuthorizationAsync(factory);

        Assert.Equal(HttpStatusCode.BadGateway, status);
        Assert.DoesNotContain("secret", body);
        // The raw data is kept so the failure can be investigated, but nothing is stored or analysed after it.
        Assert.Single(factory.AnalysisInputs.All);
        Assert.Empty(factory.Transactions.Stored);
        Assert.Null(factory.Analyser.ReceivedTransactions);
        Assert.Equal(["store"], factory.CallOrder);
    }

    [Fact]
    public async Task CallbackWithUnknownState_ReturnsBadRequest()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/open-banking/callback?code=code&state=unknown");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Linket er ikke længere gyldigt", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CallbackPageFont_IsServedFromTheApi()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/fonts/sora-latin.woff2");

        response.EnsureSuccessStatusCode();
        Assert.Equal("font/woff2", response.Content.Headers.ContentType!.MediaType);
    }

    private static async Task<(HttpStatusCode Status, string Body)> CompleteAuthorizationAsync(
        OpenBankingWebApplicationFactory factory)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await client.GetAsync("/api/open-banking/authorizations?country=DK&aspspName=Demo%20Bank");
        var response = await client.GetAsync($"/api/open-banking/callback?code=code&state={factory.Provider.State}");
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    public sealed class OpenBankingWebApplicationFactory : WebApplicationFactory<Program>
    {
        public List<string> CallOrder { get; } = [];
        public FakeEnableBankingClient Provider { get; } = new();
        public InMemoryAnalysisInputRepository AnalysisInputs { get; }
        public InMemoryTransactionRepository Transactions { get; }
        public FakeTransactionAnalysisClient Analyser { get; }
        public InMemoryAnalysisResultRepository AnalysisResults { get; }
        public InMemoryAnalysisCatalog Catalog { get; } = new();

        public OpenBankingWebApplicationFactory()
        {
            AnalysisInputs = new InMemoryAnalysisInputRepository(CallOrder);
            Transactions = new InMemoryTransactionRepository(CallOrder);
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
                services.RemoveAll<ITransactionRepository>();
                services.AddSingleton<ITransactionRepository>(Transactions);
                services.RemoveAll<ITransactionAnalysisClient>();
                services.AddSingleton<ITransactionAnalysisClient>(Analyser);
                services.RemoveAll<IAnalysisResultRepository>();
                services.AddSingleton<IAnalysisResultRepository>(AnalysisResults);
                services.RemoveAll<IAnalysisCatalog>();
                services.AddSingleton<IAnalysisCatalog>(Catalog);
            });
        }
    }

    public sealed class InMemoryAnalysisInputRepository(List<string> callOrder) : IAnalysisInputRepository
    {
        private readonly Dictionary<Guid, AnalysisInput> _analysisInputs = [];

        public IReadOnlyCollection<AnalysisInput> All => _analysisInputs.Values;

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

        public Exception? DeleteFailure { get; set; }

        public Task<bool> DeleteAsync(Guid analysisId, CancellationToken cancellationToken = default) =>
            DeleteFailure is not null
                ? Task.FromException<bool>(DeleteFailure)
                : Task.FromResult(_analysisInputs.Remove(analysisId));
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

        public Task<IReadOnlyList<ClaudeCallDiagnostic>?> GetClaudeCallsAsync(Guid analysisId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_results.TryGetValue(analysisId, out var result) ? result.ClaudeCalls : null);

        public Task<TransactionAnalysisResult?> GetAsync(Guid analysisId, CancellationToken cancellationToken = default) =>
            ReadFailure is not null
                ? Task.FromException<TransactionAnalysisResult?>(ReadFailure)
                : Task.FromResult(_results.GetValueOrDefault(analysisId));
    }

    public sealed class InMemoryTransactionRepository(List<string> callOrder) : ITransactionRepository
    {
        public List<(Guid AnalysisId, IReadOnlyList<Transaction> Transactions)> Stored { get; } = [];

        public Exception? Failure { get; set; }

        public Task StoreAsync(
            Guid analysisId,
            IReadOnlyList<Transaction> transactions,
            CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                return Task.FromException(Failure);
            }

            Stored.Add((analysisId, transactions));
            callOrder.Add("store-transactions");
            return Task.CompletedTask;
        }

        public Exception? ReadFailure { get; set; }

        public Task<IReadOnlyList<Transaction>?> ListAsync(Guid analysisId, CancellationToken cancellationToken = default) =>
            ReadFailure is not null
                ? Task.FromException<IReadOnlyList<Transaction>?>(ReadFailure)
                : Task.FromResult(Stored.Where(x => x.AnalysisId == analysisId).Select(x => x.Transactions).FirstOrDefault());
    }

    public sealed class InMemoryAnalysisCatalog : IAnalysisCatalog
    {
        public List<AnalysisOverview> Analyses { get; } = [];
        public int? RequestedTake { get; private set; }
        public Exception? ReadFailure { get; set; }

        public Task<IReadOnlyList<AnalysisOverview>> ListRecentAsync(int take, CancellationToken cancellationToken = default)
        {
            RequestedTake = take;
            return ReadFailure is not null
                ? Task.FromException<IReadOnlyList<AnalysisOverview>>(ReadFailure)
                : Task.FromResult<IReadOnlyList<AnalysisOverview>>(Analyses.Take(take).ToList());
        }
    }

    public sealed class FakeTransactionAnalysisClient(List<string> callOrder) : ITransactionAnalysisClient
    {
        public IReadOnlyList<Transaction>? ReceivedTransactions { get; private set; }
        public TransactionAnalysisResult? Returned { get; private set; }
        public TransactionAnalysisException? Failure { get; set; }

        public Task<TransactionAnalysisResult> AnalyseAsync(
            Guid analysisId,
            IReadOnlyList<Transaction> transactions,
            CancellationToken cancellationToken = default)
        {
            ReceivedTransactions = transactions;
            callOrder.Add("analyse");
            if (Failure is not null)
            {
                return Task.FromException<TransactionAnalysisResult>(Failure);
            }

            Returned = new TransactionAnalysisResult(
                analysisId,
                AnalysisStatus.Completed,
                new AnalysisSummary(transactions.Count, [new CurrencyTotal("DKK", 500, 1_000, -500)], null),
                [
                    new AnalysisFlag(
                        "TEST_RULE",
                        "Raised by the fake analyser.",
                        "Matched the test indicator.",
                        FlagSeverity.Medium,
                        [transactions[0].TransactionId])
                ]);
            return Task.FromResult(Returned);
        }
    }

    public sealed class FakeEnableBankingClient : IEnableBankingApiClient
    {
        public string? State { get; private set; }
        public EnableBankingApiException? TransactionsFailure { get; set; }
        public string? FirstPageOverride { get; set; }
        public TaskCompletionSource? SessionGate { get; set; }
        public TaskCompletionSource SessionRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int SessionsCreated => _sessionsCreated;
        private int _sessionsCreated;

        public Task<JsonElement> GetApplicationAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Json("{}"));

        public Task<Uri> StartAuthorizationAsync(string country, string aspspName, string state, CancellationToken cancellationToken = default)
        {
            State = state;
            return Task.FromResult(new Uri("https://auth.example/continue"));
        }

        public async Task<JsonElement> CreateSessionAsync(string authorizationCode, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _sessionsCreated);
            SessionRequested.TrySetResult();
            if (SessionGate is not null)
            {
                await SessionGate.Task;
            }

            return Json(SessionJson);
        }

        // Two pages per account, linked by a continuation key.
        public Task<JsonElement> GetTransactionsAsync(string accountId, DateOnly dateFrom, DateOnly dateTo, string? continuationKey = null, CancellationToken cancellationToken = default) =>
            TransactionsFailure is not null
                ? Task.FromException<JsonElement>(TransactionsFailure)
                : Task.FromResult(Json(continuationKey is null ? FirstPageOverride ?? FirstPageJson : SecondPageJson));

        private static JsonElement Json(string text)
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
    }
}
