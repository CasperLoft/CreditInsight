using System.Text.Json.Serialization;
using CreditInsight.Api.OpenBanking;
using CreditInsight.Api.ClaudeCalls;
using CreditInsight.Api.RawData;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Application.Transactions;
using CreditInsight.Infrastructure;
using CreditInsight.Infrastructure.EnableBanking;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.AddAzureBlobServiceClient("blobs");

builder.Services.AddOpenApi();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<AuthorizationStateStore>();
builder.Services.AddScoped<OpenBankingCallbackProcessor>();
builder.Services.AddScoped<OpenBankingAnalysisOrchestrator>();
// Analysis statuses and severities are part of the POC response; names read better than numbers.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Resolve eagerly so a missing or malformed private key fails at startup, not on the first call.
app.Services.GetRequiredService<IEnableBankingJwtProvider>().GetToken();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "CreditInsight API v1"));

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

    // Dev-only: the stored Enable Banking responses of an analysis, checked against their SHA-256.
    app.MapRawDataEndpoints();

    // Results may contain financial information; this unauthenticated endpoint is for local development only.
    app.MapGet("/api/analyses/{analysisId:guid}/result", async (
        Guid analysisId, IAnalysisResultRepository repository, ILogger<Program> logger,
        CancellationToken cancellationToken) =>
    {
        try
        {
            var result = await repository.GetAsync(analysisId, cancellationToken);
            return result is null ? Results.NotFound() : Results.Ok(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not read result for analysis {AnalysisId}.", analysisId);
            return Results.Problem("The analysis result could not be read.", statusCode: StatusCodes.Status500InternalServerError);
        }
    })
        .WithName("GetAnalysisResult")
        .WithSummary("Returns a stored analysis result.")
        .WithDescription("Returns 404 if no result has been stored, including when analysis is not finished. Local development only.")
        .Produces<TransactionAnalysisResult>()
        .Produces(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError);

    // Claude diagnostics may contain financial and personal information.
    app.MapGet("/api/analyses/{analysisId:guid}/claude-calls", async (
        Guid analysisId, IAnalysisResultRepository repository, ITransactionRepository transactionRepository,
        CancellationToken cancellationToken) =>
    {
        try
        {
            var calls = await repository.GetClaudeCallsAsync(analysisId, cancellationToken);
            if (calls is null) return Results.NotFound();
            var transactions = await transactionRepository.ListAsync(analysisId, cancellationToken);
            return Results.Ok(ClaudeCallsResponse.Create(analysisId, calls, transactions ?? []));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // Exception details can contain stored diagnostic text.
            return Results.Problem("Claude call diagnostics could not be read.", statusCode: StatusCodes.Status500InternalServerError);
        }
    })
        .WithName("GetClaudeCalls")
        .WithSummary("Returns Claude call diagnostics for an analysis (local development only).")
        .Produces<ClaudeCallsResponse>()
        .Produces(StatusCodes.Status404NotFound);

    app.MapGet("/api/analyses", async (
        int? take, IAnalysisCatalog catalog, ILogger<Program> logger, CancellationToken cancellationToken) =>
    {
        if (take is < 1 or > 200)
        {
            return Results.Problem("take must be between 1 and 200.", statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            return Results.Ok(await catalog.ListRecentAsync(take ?? 50, cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not list analyses.");
            return Results.Problem("The analyses could not be listed.", statusCode: StatusCodes.Status500InternalServerError);
        }
    })
        .WithName("ListAnalyses")
        .WithSummary("Lists stored analyses, most recently retrieved first.")
        .WithDescription("take defaults to 50 and allows 1 to 200. Analyses without a stored result have no status. Local development only.")
        .Produces<IReadOnlyList<AnalysisOverview>>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status500InternalServerError);

    app.MapGet("/api/analyses/{analysisId:guid}/transactions", async (
        Guid analysisId, ITransactionRepository repository, ILogger<Program> logger,
        CancellationToken cancellationToken) =>
    {
        try
        {
            var transactions = await repository.ListAsync(analysisId, cancellationToken);
            return transactions is null ? Results.NotFound() : Results.Ok(transactions);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not read transactions for analysis {AnalysisId}.", analysisId);
            return Results.Problem("The transactions could not be read.", statusCode: StatusCodes.Status500InternalServerError);
        }
    })
        .WithName("ListAnalysisTransactions")
        .WithSummary("Returns the stored transactions of an analysis.")
        .WithDescription("In raw-data order. Flags refer to these by transactionId. Returns 404 for an unknown analysis. Local development only.")
        .Produces<IReadOnlyList<Transaction>>()
        .Produces(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError);

    app.MapDelete("/api/analyses/{analysisId:guid}", async (
        Guid analysisId, IAnalysisInputRepository repository, ILogger<Program> logger,
        CancellationToken cancellationToken) =>
    {
        try
        {
            return await repository.DeleteAsync(analysisId, cancellationToken) ? Results.NoContent() : Results.NotFound();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not delete analysis {AnalysisId}.", analysisId);
            return Results.Problem("The analysis could not be fully deleted.", statusCode: StatusCodes.Status500InternalServerError);
        }
    })
        .WithName("DeleteAnalysis")
        .WithSummary("Deletes an analysis with its result, transactions and raw provider data.")
        .WithDescription("Removes the database rows and the raw data blob. Returns 404 for an unknown analysis. Local development only.")
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status500InternalServerError);
}

app.UseHttpsRedirection();
// Serves the self-hosted Sora font of the callback page.
app.UseStaticFiles();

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
    OpenBankingAnalysisOrchestrator orchestrator,
    IOptions<EnableBankingOptions> options,
    IHostApplicationLifetime lifetime,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    // The applicant's browser lands here, so every outcome is a page for the applicant, never analysis data. A repeated
    // request for the same state, such as a reload while the analysis runs, gets the first request's page, not an error.
    var outcome = string.IsNullOrWhiteSpace(state) ? null : stateStore.CompleteOnce(state, CompleteAsync);
    if (outcome is not { } started)
    {
        return CallbackPage.Expired();
    }

    // The run uses the first request's scoped services, so that request waits for it even if the browser goes away.
    return started.IsFirst ? await started.Outcome : await started.Outcome.WaitAsync(cancellationToken);

    async Task<CallbackPage> CompleteAsync()
    {
        if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code))
        {
            return CallbackPage.NotCompleted();
        }

        var lookbackDays = options.Value.TransactionLookbackDays;
        try
        {
            // Not the request's token: a reload or closed tab must not stop the run halfway.
            var completed = await orchestrator.RunAsync(code, lookbackDays, lifetime.ApplicationStopping);
            return CallbackPage.Received(completed.AccountHolderName, lookbackDays);
        }
        catch (OpenBankingAnalysisException exception)
        {
            var statusCode = OpenBankingAnalysisFailure.LogAndGetStatusCode(exception, logger);
            // Once the bank data is stored the applicant's part is done: Keyhole can analyse it again from storage.
            return exception.InputStored
                ? CallbackPage.Received(exception.AccountHolderName, lookbackDays, statusCode)
                : CallbackPage.NotReceived(statusCode, exception.AnalysisId);
        }
    }
});

app.Run();

public partial class Program;
