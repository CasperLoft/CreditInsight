using System.Text;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;

namespace CreditInsight.Api.RawData;

/// <summary>
/// Development-only endpoints for reading the stored Enable Banking responses of an analysis without a blob storage
/// browser. Everything is read through <see cref="IAnalysisInputRepository"/>, so raw data that fails its integrity
/// check is never served.
/// </summary>
/// <remarks>
/// Raw responses are personal financial data and the API has no authentication yet, so these must not be mapped
/// outside Development.
/// </remarks>
internal static class RawDataEndpoints
{
    private const string Prefix = "/dev/analyses/{analysisId:guid}/raw";

    public static void MapRawDataEndpoints(this IEndpointRouteBuilder app)
    {
        // An index of what was stored, linking to each response.
        app.MapGet(Prefix, (Guid analysisId, IAnalysisInputRepository repository, ILogger<Program> logger,
                CancellationToken cancellationToken) =>
            ReadAsync(analysisId, repository, logger, cancellationToken, input => Results.Ok(RawDataIndex.From(input))));

        app.MapGet($"{Prefix}/session", (Guid analysisId, IAnalysisInputRepository repository,
                ILogger<Program> logger, CancellationToken cancellationToken) =>
            ReadAsync(analysisId, repository, logger, cancellationToken, input => Json(input.RawProviderSessionJson)));

        app.MapGet($"{Prefix}/accounts/{{accountId}}/pages/{{pageOrder:int}}", (Guid analysisId, string accountId,
                int pageOrder, IAnalysisInputRepository repository, ILogger<Program> logger,
                CancellationToken cancellationToken) =>
            ReadAsync(analysisId, repository, logger, cancellationToken, input =>
                input.RawProviderResponsePages.FirstOrDefault(page =>
                        // Routing decodes every escape in a segment except %2F, so an escaped '/' arrives still escaped.
                        string.Equals(page.AccountId, accountId.Replace("%2F", "/", StringComparison.OrdinalIgnoreCase), StringComparison.Ordinal) &&
                        page.PageOrder == pageOrder)
                    is { } page
                    ? Json(page.RawJson)
                    : Results.Problem("The analysis has no such response page.", statusCode: StatusCodes.Status404NotFound)));
    }

    private static async Task<IResult> ReadAsync(
        Guid analysisId,
        IAnalysisInputRepository repository,
        ILogger logger,
        CancellationToken cancellationToken,
        Func<AnalysisInput, IResult> respond)
    {
        try
        {
            return await repository.GetAsync(analysisId, cancellationToken) is { } input
                ? respond(input)
                : Results.Problem("The analysis was not found.", statusCode: StatusCodes.Status404NotFound);
        }
        catch (AnalysisInputPersistenceException exception)
        {
            // The message is written to be safe to show; storage details stay in the inner exception.
            logger.LogWarning(exception, "Raw data of analysis {AnalysisId} could not be read.", analysisId);
            return Results.Problem(exception.Message, statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    // The response exactly as Enable Banking returned it, not re-serialized.
    private static IResult Json(string rawJson) => Results.Text(rawJson, "application/json", Encoding.UTF8);
}

internal sealed record RawDataIndex(
    Guid AnalysisId,
    string Provider,
    string? ProviderSessionId,
    DateTimeOffset RetrievedAtUtc,
    string Session,
    IReadOnlyList<RawDataIndexAccount> Accounts)
{
    public static RawDataIndex From(AnalysisInput input)
    {
        var basePath = $"/dev/analyses/{input.AnalysisId:D}/raw";
        return new RawDataIndex(
            input.AnalysisId,
            input.ProviderName,
            input.ProviderSessionId,
            input.RetrievedAtUtc,
            $"{basePath}/session",
            input.RawProviderResponsePages
                .GroupBy(page => page.AccountId, StringComparer.Ordinal)
                .Select(account => new RawDataIndexAccount(
                    account.Key,
                    account
                        .Select(page => new RawDataIndexPage(
                            page.PageOrder,
                            page.RetrievedAtUtc,
                            $"{basePath}/accounts/{Uri.EscapeDataString(account.Key)}/pages/{page.PageOrder}"))
                        .ToList()))
                .ToList());
    }
}

internal sealed record RawDataIndexAccount(string AccountId, IReadOnlyList<RawDataIndexPage> Pages);

internal sealed record RawDataIndexPage(int PageOrder, DateTimeOffset RetrievedAtUtc, string Href);
