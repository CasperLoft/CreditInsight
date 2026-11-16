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
        // Every endpoint reads through the repository, so each can answer 404 (unknown analysis) or 500 (raw data
        // missing or changed since it was stored).
        var group = app.MapGroup(Prefix)
            .WithTags("Raw data (development only)")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // An index of what was stored, linking to each response.
        group.MapGet("", (Guid analysisId, IAnalysisInputRepository repository, ILogger<Program> logger,
                CancellationToken cancellationToken) =>
            ReadAsync(analysisId, repository, logger, cancellationToken, input => Results.Ok(RawDataIndex.From(input))))
            .WithName("GetRawDataIndex")
            .WithSummary("Lists the stored Enable Banking responses of an analysis.")
            .WithDescription(
                "Returns the analysis metadata and a link to the session response and to every transaction page, " +
                "grouped by account in retrieval order. The responses themselves are not included.")
            .Produces<RawDataIndex>();

        group.MapGet("/session", (Guid analysisId, IAnalysisInputRepository repository,
                ILogger<Program> logger, CancellationToken cancellationToken) =>
            ReadAsync(analysisId, repository, logger, cancellationToken, input => Json(input.RawProviderSessionJson)))
            .WithName("GetRawSessionResponse")
            .WithSummary("Returns the stored session response of an analysis.")
            .WithDescription(
                "The response to the Enable Banking session request, byte for byte as Enable Banking returned it, " +
                "after its blob passed the SHA-256 check.")
            .Produces(StatusCodes.Status200OK, contentType: "application/json");

        group.MapGet("/accounts/{accountId}/pages/{pageOrder:int}", (Guid analysisId, string accountId,
                int pageOrder, IAnalysisInputRepository repository, ILogger<Program> logger,
                CancellationToken cancellationToken) =>
            ReadAsync(analysisId, repository, logger, cancellationToken, input =>
                input.RawProviderResponsePages.FirstOrDefault(page =>
                        // Routing decodes every escape in a segment except %2F, so an escaped '/' arrives still escaped.
                        string.Equals(page.AccountId, accountId.Replace("%2F", "/", StringComparison.OrdinalIgnoreCase), StringComparison.Ordinal) &&
                        page.PageOrder == pageOrder)
                    is { } page
                    ? Json(page.RawJson)
                    : Results.Problem("The analysis has no such response page.", statusCode: StatusCodes.Status404NotFound)))
            .WithName("GetRawTransactionPage")
            .WithSummary("Returns one stored transaction page of an account.")
            .WithDescription(
                "One paginated Enable Banking transactions response, byte for byte as returned, after its blob passed " +
                "the SHA-256 check. accountId is the Enable Banking account UID, URL-escaped; pageOrder starts at 0. " +
                "The links in the index have both filled in.")
            .Produces(StatusCodes.Status200OK, contentType: "application/json");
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
