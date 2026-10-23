using System.Net;
using System.Text;
using CreditInsight.Application.Abstractions;
using CreditInsight.Infrastructure.EnableBanking;
using Microsoft.Extensions.Options;

namespace CreditInsight.Tests;

public sealed class EnableBankingApiClientTests
{
    [Fact]
    public async Task StartAuthorization_SendsJwtAndExpectedProviderPayload()
    {
        var handler = new RecordingHandler("{\"url\":\"https://auth.example/continue\"}");
        var client = CreateClient(handler);

        var result = await client.StartAuthorizationAsync("DK", "Demo Bank", "state-value");

        Assert.Equal("https://auth.example/continue", result.ToString());
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("Bearer", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal("test-jwt", handler.Request.Headers.Authorization.Parameter);
        var body = handler.RequestBody;
        Assert.Contains("\"name\":\"Demo Bank\"", body);
        Assert.Contains("\"country\":\"DK\"", body);
        Assert.Contains("\"state\":\"state-value\"", body);
        Assert.Contains("https://localhost:7118/api/open-banking/callback", body);
    }

    [Fact]
    public async Task GetTransactions_IncludesDateRangeAndContinuationKey()
    {
        var handler = new RecordingHandler("{\"transactions\":[]}");
        var client = CreateClient(handler);

        await client.GetTransactionsAsync("account/1", new DateOnly(2026, 7, 25), new DateOnly(2026, 10, 23), "next page");

        Assert.Equal("/accounts/account%2F1/transactions?date_from=2026-07-25&date_to=2026-10-23&continuation_key=next%20page", handler.Request!.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task ProviderFailure_DoesNotExposeProviderResponseBody()
    {
        var handler = new RecordingHandler("sensitive provider response", HttpStatusCode.BadRequest);
        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<EnableBankingApiException>(() =>
            client.CreateSessionAsync("authorization-code"));

        Assert.Equal(HttpStatusCode.BadRequest, exception.StatusCode);
        Assert.DoesNotContain("sensitive", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static EnableBankingApiClient CreateClient(RecordingHandler handler) => new(
        new HttpClient(handler) { BaseAddress = new Uri("https://api.enablebanking.com/") },
        new StubJwtProvider(),
        Options.Create(new EnableBankingOptions
        {
            ApplicationId = "application-id",
            PrivateKeyPem = "unused-in-test",
            CallbackUrl = "https://localhost:7118/api/open-banking/callback"
        }),
        TimeProvider.System);

    private sealed class StubJwtProvider : IEnableBankingJwtProvider
    {
        public string GetToken() => "test-jwt";
    }

    private sealed class RecordingHandler(string response, HttpStatusCode statusCode = HttpStatusCode.OK) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string RequestBody { get; private set; } = "";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            RequestBody = request.Content?.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult() ?? "";
            return Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json")
            });
        }
    }
}
