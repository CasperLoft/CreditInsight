using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;

namespace CreditInsight.Api.OpenBanking;

/// <summary>
/// Logs a pipeline failure and picks the status code of the page shown for it. Logs carry the analysis ID and status
/// codes only: never provider bodies, database messages or the analyser's error text.
/// </summary>
internal static class OpenBankingAnalysisFailure
{
    public static int LogAndGetStatusCode(OpenBankingAnalysisException exception, ILogger logger)
    {
        var (cause, statusCode) = exception.InnerException switch
        {
            EnableBankingApiException provider =>
                ($"Enable Banking status {(int)provider.StatusCode}", StatusCodes.Status502BadGateway),
            AnalysisInputPersistenceException => ("input storage failure", StatusCodes.Status503ServiceUnavailable),
            // The message names the invalid field but never a value, yet it still stays out of the logs.
            TransactionNormalizationException => ("normalization failure", StatusCodes.Status502BadGateway),
            TransactionPersistenceException => ("transaction database failure", StatusCodes.Status503ServiceUnavailable),
            TransactionAnalysisException analysis => ($"analysis failure {analysis.Failure}", analysis.Failure switch
            {
                TransactionAnalysisFailure.Unavailable => StatusCodes.Status503ServiceUnavailable,
                TransactionAnalysisFailure.TimedOut => StatusCodes.Status504GatewayTimeout,
                _ => StatusCodes.Status502BadGateway
            }),
            AnalysisResultPersistenceException => ("result database failure", StatusCodes.Status503ServiceUnavailable),
            _ => ("unexpected failure", StatusCodes.Status500InternalServerError)
        };

        logger.LogWarning(
            "Open-banking analysis {AnalysisId} failed ({Cause}); input stored: {InputStored}.",
            exception.AnalysisId,
            cause,
            exception.InputStored);
        return statusCode;
    }
}
