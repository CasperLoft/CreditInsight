using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CreditInsight.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace CreditInsight.Infrastructure.EnableBanking;

public sealed class EnableBankingApiClient(
    HttpClient httpClient,
    IEnableBankingJwtProvider jwtProvider,
    IOptions<EnableBankingOptions> options,
    TimeProvider clock) : IEnableBankingApiClient
{
    private readonly EnableBankingOptions _options = options.Value;

    public Task<JsonElement> GetApplicationAsync(CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Get, "application", null, cancellationToken);

    public async Task<Uri> StartAuthorizationAsync(
        string country,
        string aspspName,
        string state,
        CancellationToken cancellationToken = default)
    {
        var body = new
        {
            access = new { valid_until = clock.GetUtcNow().AddDays(_options.AccessValidDays).ToString("O") },
            aspsp = new { name = aspspName, country },
            state,
            redirect_url = _options.CallbackUrl,
            psu_type = "personal"
        };

        var response = await SendAsync(HttpMethod.Post, "auth", body, cancellationToken);
        if (!response.TryGetProperty("url", out var url) || !Uri.TryCreate(url.GetString(), UriKind.Absolute, out var authorizationUrl))
        {
            throw new EnableBankingApiException(System.Net.HttpStatusCode.BadGateway);
        }

        return authorizationUrl;
    }

    public Task<JsonElement> CreateSessionAsync(string authorizationCode, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, "sessions", new { code = authorizationCode }, cancellationToken);

    public Task<JsonElement> GetTransactionsAsync(
        string accountId,
        DateOnly dateFrom,
        DateOnly dateTo,
        string? continuationKey = null,
        CancellationToken cancellationToken = default)
    {
        var path = $"accounts/{Uri.EscapeDataString(accountId)}/transactions";
        var query = new List<string>
        {
            $"date_from={Uri.EscapeDataString(dateFrom.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))}",
            $"date_to={Uri.EscapeDataString(dateTo.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))}"
        };

        if (!string.IsNullOrWhiteSpace(continuationKey))
        {
            query.Add($"continuation_key={Uri.EscapeDataString(continuationKey)}");
        }

        return SendAsync(HttpMethod.Get, $"{path}?{string.Join("&", query)}", null, cancellationToken);
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = body is null ? null : new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwtProvider.GetToken());

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new EnableBankingApiException(response.StatusCode);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return document.RootElement.Clone();
    }
}
