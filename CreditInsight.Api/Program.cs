using System.Text.Json;
using CreditInsight.Api.OpenBanking;
using CreditInsight.Application.Abstractions;
using CreditInsight.Infrastructure;
using CreditInsight.Infrastructure.EnableBanking;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<AuthorizationStateStore>();

var app = builder.Build();

// Resolve eagerly so a missing or malformed private key fails at startup, not on the first call.
app.Services.GetRequiredService<IEnableBankingJwtProvider>().GetToken();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    // Dev-only smoke test: succeeds only if Enable Banking accepts our application ID and signed JWT.
    app.MapGet("/dev/enablebanking/application", async (
        IEnableBankingApiClient enableBanking,
        CancellationToken cancellationToken) =>
    {
        try
        {
            return Results.Ok(await enableBanking.GetApplicationAsync(cancellationToken));
        }
        catch (EnableBankingApiException exception)
        {
            return Results.Problem(
                $"Enable Banking rejected the request with status {(int)exception.StatusCode}.",
                statusCode: StatusCodes.Status502BadGateway);
        }
    });
}

app.UseHttpsRedirection();

app.MapGet("/api/open-banking/authorizations", async (
    string country,
    string aspspName,
    AuthorizationStateStore stateStore,
    IEnableBankingApiClient enableBanking,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (country.Length != 2 || string.IsNullOrWhiteSpace(aspspName))
    {
        return Results.BadRequest(new { error = "country must be a two-letter ISO code and aspspName is required." });
    }

    var state = stateStore.Create();
    try
    {
        var authorizationUrl = await enableBanking.StartAuthorizationAsync(
            country.ToUpperInvariant(), aspspName, state, cancellationToken);
        return Results.Redirect(authorizationUrl.ToString());
    }
    catch (EnableBankingApiException exception)
    {
        stateStore.Remove(state);
        logger.LogWarning("Enable Banking authorization start failed with status {StatusCode}.", (int)exception.StatusCode);
        return Results.Problem("Could not start bank authorization.", statusCode: StatusCodes.Status502BadGateway);
    }
});

app.MapGet("/api/open-banking/callback", async (
    string? code,
    string? state,
    string? error,
    AuthorizationStateStore stateStore,
    IEnableBankingApiClient enableBanking,
    IOptions<EnableBankingOptions> options,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(state) || !stateStore.Consume(state))
    {
        return Results.BadRequest(new { error = "The authorization request is invalid or has expired." });
    }

    if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code))
    {
        return Results.BadRequest(new { error = "Bank authorization was not completed." });
    }

    try
    {
        var session = await enableBanking.CreateSessionAsync(code, cancellationToken);
        var dateTo = DateOnly.FromDateTime(DateTime.UtcNow);
        var dateFrom = dateTo.AddDays(-options.Value.TransactionLookbackDays);
        var accounts = new List<object>();

        foreach (var accountId in GetAccountIds(session))
        {
            var pages = new List<JsonElement>();
            string? continuationKey = null;
            do
            {
                var page = await enableBanking.GetTransactionsAsync(
                    accountId, dateFrom, dateTo, continuationKey, cancellationToken);
                pages.Add(page);
                continuationKey = GetContinuationKey(page);
            } while (!string.IsNullOrWhiteSpace(continuationKey));

            accounts.Add(new { accountId, transactionPages = pages });
        }

        return Results.Ok(new { session, accounts });
    }
    catch (EnableBankingApiException exception)
    {
        logger.LogWarning("Enable Banking callback processing failed with status {StatusCode}.", (int)exception.StatusCode);
        return Results.Problem("Could not retrieve bank account information.", statusCode: StatusCodes.Status502BadGateway);
    }
});

app.Run();

static IEnumerable<string> GetAccountIds(JsonElement session)
{
    if (!session.TryGetProperty("accounts", out var accounts) || accounts.ValueKind != JsonValueKind.Array)
    {
        yield break;
    }

    foreach (var account in accounts.EnumerateArray())
    {
        if (account.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(account.GetString()))
        {
            yield return account.GetString()!;
        }
        else if (account.ValueKind == JsonValueKind.Object &&
                 account.TryGetProperty("uid", out var uid) &&
                 uid.ValueKind == JsonValueKind.String &&
                 !string.IsNullOrWhiteSpace(uid.GetString()))
        {
            yield return uid.GetString()!;
        }
    }
}

static string? GetContinuationKey(JsonElement page) =>
    page.TryGetProperty("continuation_key", out var key) && key.ValueKind == JsonValueKind.String
        ? key.GetString()
        : null;

public partial class Program;
