using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;

namespace CreditInsight.Api.OpenBanking;

/// <summary>
/// Turns a pipeline failure into a safe problem response. Responses and logs carry the analysis ID and status codes
/// only: never provider bodies, database messages or the analyser's error text.
/// </summary>
internal static class OpenBankingAnalysisProblem
{
    public static IResult From(OpenBankingAnalysisException exception, ILogger logger)
    {
        var (statusCode, detail) = exception.InnerException switch
        {
            EnableBankingApiException provider => LogAndDescribe(
                logger, exception, $"Enable Banking status {(int)provider.StatusCode}",
                StatusCodes.Status502BadGateway, "Could not retrieve bank account information."),
            AnalysisInputPersistenceException => LogAndDescribe(
                logger, exception, "input storage failure",
                StatusCodes.Status503ServiceUnavailable,
                exception.InputStored
                    ? "Could not read the stored bank data back for analysis."
                    : "Could not store the bank data. Please try again."),
            // The message names the invalid field but never a value, yet it still stays out of the response.
            TransactionNormalizationException => LogAndDescribe(
                logger, exception, "normalization failure",
                StatusCodes.Status502BadGateway, "The bank data could not be processed."),
            TransactionPersistenceException => LogAndDescribe(
                logger, exception, "transaction database failure",
                StatusCodes.Status503ServiceUnavailable, "Could not store the transactions. Please try again."),
            TransactionAnalysisException analysis => LogAndDescribe(
                logger, exception, $"analysis failure {analysis.Failure}",
                analysis.Failure switch
                {
                    TransactionAnalysisFailure.Unavailable => StatusCodes.Status503ServiceUnavailable,
                    TransactionAnalysisFailure.TimedOut => StatusCodes.Status504GatewayTimeout,
                    _ => StatusCodes.Status502BadGateway
                },
                analysis.Failure switch
                {
                    TransactionAnalysisFailure.Unavailable => "The analysis service is unavailable.",
                    TransactionAnalysisFailure.TimedOut => "The analysis service did not respond in time.",
                    TransactionAnalysisFailure.Rejected => "The analysis service could not analyse the bank data.",
                    _ => "The analysis service failed."
                }),
            AnalysisResultPersistenceException => LogAndDescribe(
                logger, exception, "result database failure",
                StatusCodes.Status503ServiceUnavailable, "Could not store the analysis result. Please try again."),
            _ => LogAndDescribe(
                logger, exception, "unexpected failure",
                StatusCodes.Status500InternalServerError, "The analysis could not be completed.")
        };

        if (exception.InputStored)
        {
            detail += " The bank data was stored and can be found by its analysis ID.";
        }

        return Results.Problem(
            detail,
            statusCode: statusCode,
            extensions: new Dictionary<string, object?>
            {
                ["analysisId"] = exception.AnalysisId,
                ["inputStored"] = exception.InputStored
            });
    }

    private static (int StatusCode, string Detail) LogAndDescribe(
        ILogger logger,
        OpenBankingAnalysisException exception,
        string cause,
        int statusCode,
        string detail)
    {
        logger.LogWarning(
            "Open-banking analysis {AnalysisId} failed ({Cause}); input stored: {InputStored}.",
            exception.AnalysisId,
            cause,
            exception.InputStored);
        return (statusCode, detail);
    }
}
