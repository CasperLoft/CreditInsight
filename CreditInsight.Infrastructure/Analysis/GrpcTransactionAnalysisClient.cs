using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.Transactions;
using Grpc.Core;
using Microsoft.Extensions.Options;
using Proto = CreditInsight.Analysis.V1;

namespace CreditInsight.Infrastructure.Analysis;

/// <summary>
/// Transport to the Java analysis service: sends the request over gRPC with a deadline and turns gRPC failures
/// into <see cref="TransactionAnalysisException"/>. Mapping is done by <see cref="AnalysisContractMapper"/>.
/// </summary>
public sealed class GrpcTransactionAnalysisClient(
    Proto.TransactionAnalysisService.TransactionAnalysisServiceClient client,
    IOptions<AnalysisServiceOptions> options,
    TimeProvider clock) : ITransactionAnalysisClient
{
    public async Task<TransactionAnalysisResult> AnalyseAsync(
        Guid analysisId,
        IReadOnlyList<Transaction> transactions,
        CancellationToken cancellationToken = default)
    {
        Proto.AnalysisResult response;
        try
        {
            response = await client.AnalyseTransactionsAsync(
                AnalysisContractMapper.ToContract(analysisId, transactions, options.Value.AiFallbackEnabled),
                deadline: clock.GetUtcNow().UtcDateTime.AddSeconds(options.Value.TimeoutSeconds),
                cancellationToken: cancellationToken);
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled &&
                                              cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The analysis call was cancelled.", exception, cancellationToken);
        }
        catch (RpcException exception)
        {
            // The status detail is the analyser's own text and may quote the input, so only the code is reported.
            throw new TransactionAnalysisException(
                ToFailure(exception.StatusCode),
                $"The analysis service failed with status {exception.StatusCode}.",
                exception);
        }

        var result = AnalysisContractMapper.FromContract(response);
        if (result.AnalysisId != analysisId)
        {
            throw new TransactionAnalysisException(
                TransactionAnalysisFailure.InvalidResponse,
                "The analysis service returned a result for a different analysis ID.");
        }

        return result;
    }

    private static TransactionAnalysisFailure ToFailure(StatusCode statusCode) => statusCode switch
    {
        StatusCode.Unavailable => TransactionAnalysisFailure.Unavailable,
        StatusCode.DeadlineExceeded => TransactionAnalysisFailure.TimedOut,
        StatusCode.InvalidArgument => TransactionAnalysisFailure.Rejected,
        _ => TransactionAnalysisFailure.Failed
    };
}
