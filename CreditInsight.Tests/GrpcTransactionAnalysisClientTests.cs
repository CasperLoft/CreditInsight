using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Infrastructure.Analysis;
using Grpc.Core;
using Microsoft.Extensions.Options;
using Proto = CreditInsight.Analysis.V1;

namespace CreditInsight.Tests;

public sealed class GrpcTransactionAnalysisClientTests
{
    private static readonly Guid AnalysisId = Guid.Parse("3f2b8c1e-7a4d-4e9b-9c2a-1d5e6f7a8b9c");

    [Fact]
    public async Task Analyse_SendsRawProviderJsonWithDeadline()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult { AnalysisId = AnalysisId.ToString() }));
        var retrievedAtUtc = new DateTimeOffset(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

        await CreateClient(invoker).AnalyseAsync(new AnalysisInput(
            AnalysisId,
            "Enable Banking",
            "session-1",
            """{"session_id":"session-1","accounts":["account-1"]}""",
            retrievedAtUtc,
            [
                new RawProviderResponsePage("account-1", 0, """{"transactions":[],"continuation_key":"next"}""", retrievedAtUtc),
                new RawProviderResponsePage("account-1", 1, """{"transactions":[]}""", retrievedAtUtc)
            ]));

        var request = Assert.IsType<Proto.AnalysisRequest>(invoker.Request);
        Assert.Equal(AnalysisId.ToString(), request.AnalysisId);
        Assert.Equal("Enable Banking", request.ProviderName);
        Assert.Equal("""{"session_id":"session-1","accounts":["account-1"]}""", request.ProviderSessionJson);
        Assert.Collection(request.ProviderResponsePages,
            page =>
            {
                Assert.Equal("account-1", page.AccountId);
                Assert.Equal(0, page.PageOrder);
                Assert.Equal("""{"transactions":[],"continuation_key":"next"}""", page.RawJson);
            },
            page =>
            {
                Assert.Equal("account-1", page.AccountId);
                Assert.Equal(1, page.PageOrder);
                Assert.Equal("""{"transactions":[]}""", page.RawJson);
            });
        Assert.NotNull(invoker.Options.Deadline);
    }

    [Fact]
    public async Task Analyse_MapsResultWithSummaryAndFlags()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult
        {
            AnalysisId = AnalysisId.ToString(),
            Status = Proto.AnalysisStatus.Completed,
            Summary = new Proto.AnalysisSummary
            {
                TransactionCount = 2,
                CurrencyTotals = { new Proto.CurrencyTotal { Currency = "DKK", TotalInMinor = 500, TotalOutMinor = 1_250_050 } }
            },
            Flags =
            {
                new Proto.AnalysisFlag
                {
                    RuleId = "TEST_RULE",
                    Explanation = "Raised by the test.",
                    Reason = "Matched the test indicator.",
                    Severity = Proto.FlagSeverity.High,
                    TransactionIds = { "tx-1" },
                    TransactionReferences =
                    {
                        new Proto.TransactionReference
                        {
                            AccountId = "account-1", EntryReference = "tx-1", PageOrder = 0, TransactionIndex = 2
                        },
                        // No entry reference: identified by account and positions only.
                        new Proto.TransactionReference { AccountId = "account-1", PageOrder = 1, TransactionIndex = 0 }
                    }
                }
            }
        }));

        var result = await CreateClient(invoker).AnalyseAsync(EmptyInput());

        Assert.Equal(AnalysisId, result.AnalysisId);
        Assert.Equal(AnalysisStatus.Completed, result.Status);
        Assert.Equal(2, result.Summary.TransactionCount);
        Assert.Equal(new CurrencyTotal("DKK", 500, 1_250_050), Assert.Single(result.Summary.CurrencyTotals));
        var flag = Assert.Single(result.Flags);
        Assert.Equal("TEST_RULE", flag.RuleId);
        Assert.Equal("Raised by the test.", flag.Explanation);
        Assert.Equal("Matched the test indicator.", flag.Reason);
        Assert.Equal(FlagSeverity.High, flag.Severity);
        Assert.Equal(["tx-1"], flag.TransactionIds);
        Assert.Equal(
            [new TransactionReference("account-1", "tx-1", 0, 2), new TransactionReference("account-1", null, 1, 0)],
            flag.TransactionReferences);
    }

    [Fact]
    public async Task Analyse_MapsMissingSummaryAndUnknownEnumValues()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult
        {
            AnalysisId = AnalysisId.ToString(),
            Status = (Proto.AnalysisStatus)99,
            Flags = { new Proto.AnalysisFlag { RuleId = "TEST_RULE", Severity = (Proto.FlagSeverity)99 } }
        }));

        var result = await CreateClient(invoker).AnalyseAsync(EmptyInput());

        Assert.Equal(AnalysisStatus.Unknown, result.Status);
        Assert.Equal(0, result.Summary.TransactionCount);
        Assert.Empty(result.Summary.CurrencyTotals);
        Assert.Equal(FlagSeverity.Unknown, Assert.Single(result.Flags).Severity);
    }

    [Fact]
    public async Task Analyse_RejectsInvalidAnalysisIdInResponse()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult { AnalysisId = "not-a-guid" }));

        await Assert.ThrowsAsync<TransactionAnalysisException>(() =>
            CreateClient(invoker).AnalyseAsync(EmptyInput()));
    }

    [Fact]
    public async Task Analyse_WrapsGrpcFailure()
    {
        var invoker = new StubCallInvoker(Task.FromException<Proto.AnalysisResult>(
            new RpcException(new Status(StatusCode.Unavailable, "connection refused"))));

        var exception = await Assert.ThrowsAsync<TransactionAnalysisException>(() =>
            CreateClient(invoker).AnalyseAsync(EmptyInput()));

        Assert.Contains("Unavailable", exception.Message);
        Assert.DoesNotContain("connection refused", exception.Message);
        Assert.Equal(TransactionAnalysisFailure.Unavailable, exception.Failure);
        Assert.IsType<RpcException>(exception.InnerException);
    }

    [Theory]
    [InlineData(StatusCode.Unavailable, TransactionAnalysisFailure.Unavailable)]
    [InlineData(StatusCode.DeadlineExceeded, TransactionAnalysisFailure.TimedOut)]
    [InlineData(StatusCode.InvalidArgument, TransactionAnalysisFailure.Rejected)]
    [InlineData(StatusCode.Internal, TransactionAnalysisFailure.Failed)]
    public async Task Analyse_ClassifiesGrpcFailure(StatusCode statusCode, TransactionAnalysisFailure expected)
    {
        var invoker = new StubCallInvoker(Task.FromException<Proto.AnalysisResult>(
            new RpcException(new Status(statusCode, "detail"))));

        var exception = await Assert.ThrowsAsync<TransactionAnalysisException>(() =>
            CreateClient(invoker).AnalyseAsync(EmptyInput()));

        Assert.Equal(expected, exception.Failure);
    }

    [Fact]
    public async Task Analyse_RejectsResultForDifferentAnalysisId()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult { AnalysisId = Guid.NewGuid().ToString() }));

        var exception = await Assert.ThrowsAsync<TransactionAnalysisException>(() =>
            CreateClient(invoker).AnalyseAsync(EmptyInput()));

        Assert.Equal(TransactionAnalysisFailure.InvalidResponse, exception.Failure);
    }

    [Fact]
    public async Task Analyse_ReportsCallerCancellationAsCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var invoker = new StubCallInvoker(Task.FromException<Proto.AnalysisResult>(
            new RpcException(new Status(StatusCode.Cancelled, "cancelled"))));

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            CreateClient(invoker).AnalyseAsync(EmptyInput(), cancellation.Token));
    }

    private static GrpcTransactionAnalysisClient CreateClient(StubCallInvoker invoker) => new(
        new Proto.TransactionAnalysisService.TransactionAnalysisServiceClient(invoker),
        Options.Create(new AnalysisServiceOptions()),
        TimeProvider.System);

    private static AnalysisInput EmptyInput() =>
        new(AnalysisId, "Enable Banking", null, "{}", DateTimeOffset.UnixEpoch, []);

    /// <summary>Answers every unary call with a fixed response and records the request.</summary>
    private sealed class StubCallInvoker(Task<Proto.AnalysisResult> response) : CallInvoker
    {
        public object? Request { get; private set; }

        public CallOptions Options { get; private set; }

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
        {
            Request = request;
            Options = options;
            return new AsyncUnaryCall<TResponse>(
                (Task<TResponse>)(object)response,
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => [],
                () => { });
        }

        public override TResponse BlockingUnaryCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
            throw new NotSupportedException();

        public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
            throw new NotSupportedException();

        public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options) =>
            throw new NotSupportedException();

        public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options) =>
            throw new NotSupportedException();
    }
}
