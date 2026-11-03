using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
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
        AnalysisInput input,
        CancellationToken cancellationToken = default)
    {
        Proto.AnalysisResult response;
        try
        {
            response = await client.AnalyseTransactionsAsync(
                AnalysisContractMapper.ToContract(input),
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
            throw new TransactionAnalysisException(
                $"The analysis service failed with status {exception.StatusCode}.", exception);
        }

        return AnalysisContractMapper.FromContract(response);
    }
}
