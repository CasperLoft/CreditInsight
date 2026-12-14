using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.Transactions;
using CreditInsight.Infrastructure.Analysis;
using Grpc.Core;
using Microsoft.Extensions.Options;
using Proto = CreditInsight.Analysis.V1;
using CounterpartiesProto = CreditInsight.Counterparties.V1;

namespace CreditInsight.Tests;

public sealed class GrpcTransactionAnalysisClientTests
{
    private static readonly Guid AnalysisId = Guid.Parse("3f2b8c1e-7a4d-4e9b-9c2a-1d5e6f7a8b9c");
    private static readonly Guid FlaggedTransactionId = Guid.Parse("0b5f7c6e-1d2a-4b3c-8e9f-a1b2c3d4e5f6");

    [Fact]
    public async Task Analyse_SendsTypedTransactionsWithDeadline()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult { AnalysisId = AnalysisId.ToString() }));
        var full = new Transaction(
            Guid.NewGuid(), "account-1", "ref-1", 12345, "DKK", TransactionDirection.Debit,
            new DateOnly(2026, 1, 2), new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 3), "Shop",
            ["Overførsel, konto nr. 12345678", "Synthetic"], "5411", new TransactionProvenance("account-1", 3, 7));
        var sparse = new Transaction(
            Guid.NewGuid(), "account-1", null, 10, "EUR", TransactionDirection.Credit,
            null, null, null, null, [], null, new TransactionProvenance("account-1", 4, 0));

        var invalidMcc = sparse with { TransactionId = Guid.NewGuid(), MerchantCategoryCode = string.Empty };
        await CreateClient(invoker).AnalyseAsync(AnalysisId, [full, sparse, invalidMcc]);

        var request = Assert.IsType<Proto.AnalysisRequest>(invoker.Request);
        Assert.Equal(AnalysisId.ToString(), request.AnalysisId);
        Assert.False(request.AiFallbackEnabled);
        Assert.Collection(request.Transactions,
            transaction =>
            {
                Assert.Equal(full.TransactionId.ToString(), transaction.TransactionId);
                Assert.Equal("account-1", transaction.AccountId);
                Assert.Equal(12345, transaction.AmountMinor);
                Assert.Equal("DKK", transaction.Currency);
                Assert.Equal(Proto.TransactionDirection.Debit, transaction.Direction);
                Assert.Equal("2026-01-02", transaction.BookingDate);
                Assert.Equal("2026-01-01", transaction.TransactionDate);
                Assert.Equal("2026-01-03", transaction.ValueDate);
                Assert.Equal("Shop", transaction.Counterparty);
                Assert.Equal("ref-1", transaction.EntryReference);
                Assert.True(transaction.HasMerchantCategoryCode);
                Assert.Equal("5411", transaction.MerchantCategoryCode);
                Assert.Equal(["Overførsel, konto nr. 12345678", "Synthetic"], transaction.RemittanceInformation);
            },
            transaction =>
            {
                Assert.Equal(Proto.TransactionDirection.Credit, transaction.Direction);
                // Absent values stay unset instead of becoming empty strings.
                Assert.False(transaction.HasBookingDate);
                Assert.False(transaction.HasTransactionDate);
                Assert.False(transaction.HasValueDate);
                Assert.False(transaction.HasCounterparty);
                Assert.False(transaction.HasEntryReference);
                Assert.False(transaction.HasMerchantCategoryCode);
                Assert.Empty(transaction.RemittanceInformation);
            },
            transaction =>
            {
                Assert.True(transaction.HasMerchantCategoryCode);
                Assert.Empty(transaction.MerchantCategoryCode);
            });
        Assert.NotNull(invoker.Options.Deadline);
    }

    [Fact]
    public async Task Analyse_MapsClaudeDiagnosticsWithoutAddingThemToPublicJson()
    {
        var response = new Proto.AnalysisResult { AnalysisId = AnalysisId.ToString() };
        response.ClaudeCalls.Add(new CounterpartiesProto.ClaudeCallDiagnostic
        {
            RequestBody = "private request", ResponseBody = "private response", HttpStatus = 200,
            Inputs = { new CounterpartiesProto.ClaudeInputDecision { InputId = 0, TransactionIds = { "tx" }, MerchantDecision = "accepted" } }
        });
        var result = await CreateClient(new StubCallInvoker(Task.FromResult(response))).AnalyseAsync(AnalysisId, []);
        var call = Assert.Single(result.ClaudeCalls);
        Assert.Equal("private response", call.ResponseBody);
        Assert.Equal("tx", Assert.Single(Assert.Single(call.Inputs).TransactionIds));
        Assert.Null(call.InputTokens);
        Assert.DoesNotContain("private", System.Text.Json.JsonSerializer.Serialize(result));
    }

    [Fact]
    public async Task Analyse_EnablesAiFallbackWhenConfigured()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult { AnalysisId = AnalysisId.ToString() }));
        var client = new GrpcTransactionAnalysisClient(
            new Proto.TransactionAnalysisService.TransactionAnalysisServiceClient(invoker),
            Options.Create(new AnalysisServiceOptions { AiFallbackEnabled = true }), TimeProvider.System);

        await client.AnalyseAsync(AnalysisId, []);

        Assert.True(Assert.IsType<Proto.AnalysisRequest>(invoker.Request).AiFallbackEnabled);
    }

    [Fact]
    public void ContractHasNoProviderJsonOrPaginationFields()
    {
        // Provider data stays in .NET: neither the request nor a transaction may carry JSON or page positions.
        var names = new[] { Proto.AnalysisRequest.Descriptor, Proto.Transaction.Descriptor, Proto.AnalysisFlag.Descriptor }
            .SelectMany(message => message.Fields.InDeclarationOrder().Select(field => field.Name))
            .ToList();

        Assert.DoesNotContain(names, name =>
            name.Contains("json", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("page", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("provider", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("references", StringComparison.OrdinalIgnoreCase));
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
                CurrencyTotals =
                {
                    new Proto.CurrencyTotal
                    {
                        Currency = "DKK", TotalInMinor = 500, TotalOutMinor = 1_250_050, DiscretionaryMinor = -1_249_550,
                        IncomeMinor = 500, FixedCostsMinor = 1_000_000, VariableSpendingMinor = 250_050,
                        DisposableMinor = -999_500, RemainingMinor = -1_249_550
                    }
                },
                PeriodStart = "2026-09-01",
                PeriodEnd = "2026-11-30"
            },
            Flags =
            {
                new Proto.AnalysisFlag
                {
                    RuleId = "TEST_RULE",
                    Explanation = "Raised by the test.",
                    Reason = "Matched the test indicator.",
                    Severity = Proto.FlagSeverity.High,
                    TransactionIds = { FlaggedTransactionId.ToString() }
                }
            }
        }));

        var result = await CreateClient(invoker).AnalyseAsync(AnalysisId, []);

        Assert.Equal(AnalysisId, result.AnalysisId);
        Assert.Equal(AnalysisStatus.Completed, result.Status);
        Assert.Equal(2, result.Summary.TransactionCount);
        Assert.Equal(
            new CurrencyTotal(
                "DKK", 500, 1_250_050, -1_249_550, new CurrencyBudget(500, 1_000_000, 250_050, -999_500, -1_249_550)),
            Assert.Single(result.Summary.CurrencyTotals));
        Assert.Equal(new AnalysisPeriod(new DateOnly(2026, 9, 1), new DateOnly(2026, 11, 30)), result.Summary.Period);
        var flag = Assert.Single(result.Flags);
        Assert.Equal("TEST_RULE", flag.RuleId);
        Assert.Equal("Raised by the test.", flag.Explanation);
        Assert.Equal("Matched the test indicator.", flag.Reason);
        Assert.Equal(FlagSeverity.High, flag.Severity);
        Assert.Equal([FlaggedTransactionId], flag.TransactionIds);
    }

    [Fact]
    public async Task Analyse_PreservesCategorizationEvidenceAndIncompleteStatus()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult
        {
            AnalysisId = AnalysisId.ToString(),
            CategorizationStatus = Proto.CategorizationStatus.Incomplete,
            MerchantCategories =
            {
                new CounterpartiesProto.MerchantCategory
                {
                    DescriptorId = FlaggedTransactionId.ToString(), MerchantCategoryCode = "7995",
                    Source = CounterpartiesProto.CategorySource.Mcc,
                    MerchantLabel = CounterpartiesProto.MerchantLabel.GamblingOperator,
                    MerchantLabelSource = CounterpartiesProto.CategorySource.Mcc,
                    Explanation = "evidence",
                    VisaMccMatch = new CounterpartiesProto.VisaMccMatch { Code = "7995", Title = "Gambling", PdfPage = 10, CatalogueEdition = "2026" }
                }
            }
        }));
        var result = await CreateClient(invoker).AnalyseAsync(AnalysisId, []);
        Assert.Equal(CategorizationStatus.Incomplete, result.CategorizationStatus);
        var category = Assert.Single(result.MerchantCategories);
        Assert.Equal(FlaggedTransactionId, category.TransactionId);
        Assert.Equal("7995", category.MerchantCategoryCode);
        Assert.Equal("Mcc", category.Source);
        Assert.Equal("GamblingOperator", category.MerchantLabel);
        Assert.Equal("Mcc", category.MerchantLabelSource);
        Assert.Equal("evidence", category.Explanation);
        Assert.Equal(new VisaMccMatch("7995", "Gambling", 10, "2026"), category.VisaMatch);
    }

    [Fact]
    public async Task Analyse_RejectsFlagWithInvalidTransactionId()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult
        {
            AnalysisId = AnalysisId.ToString(),
            Flags = { new Proto.AnalysisFlag { RuleId = "TEST_RULE", TransactionIds = { "not-a-guid" } } }
        }));

        var exception = await Assert.ThrowsAsync<TransactionAnalysisException>(() =>
            CreateClient(invoker).AnalyseAsync(AnalysisId, []));

        Assert.Equal(TransactionAnalysisFailure.InvalidResponse, exception.Failure);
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

        var result = await CreateClient(invoker).AnalyseAsync(AnalysisId, []);

        Assert.Equal(AnalysisStatus.Unknown, result.Status);
        Assert.Equal(0, result.Summary.TransactionCount);
        Assert.Empty(result.Summary.CurrencyTotals);
        Assert.Null(result.Summary.Period);
        Assert.Equal(FlagSeverity.Unknown, Assert.Single(result.Flags).Severity);
    }

    [Fact]
    public async Task Analyse_MapsSummaryWithoutPeriodToNullPeriod()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult
        {
            AnalysisId = AnalysisId.ToString(),
            Summary = new Proto.AnalysisSummary { TransactionCount = 1 }
        }));

        var result = await CreateClient(invoker).AnalyseAsync(AnalysisId, []);

        Assert.Null(result.Summary.Period);
    }

    [Theory]
    [InlineData("2026-09-01", null)]
    [InlineData(null, "2026-11-30")]
    [InlineData("01-09-2026", "2026-11-30")]
    [InlineData("2026-09-01", "2026-02-30")]
    [InlineData("2026-11-30", "2026-09-01")]
    public async Task Analyse_RejectsInvalidPeriod(string? start, string? end)
    {
        var summary = new Proto.AnalysisSummary();
        if (start is not null) summary.PeriodStart = start;
        if (end is not null) summary.PeriodEnd = end;
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult
        {
            AnalysisId = AnalysisId.ToString(),
            Summary = summary
        }));

        var exception = await Assert.ThrowsAsync<TransactionAnalysisException>(() =>
            CreateClient(invoker).AnalyseAsync(AnalysisId, []));

        Assert.Equal(TransactionAnalysisFailure.InvalidResponse, exception.Failure);
    }

    [Fact]
    public async Task Analyse_RejectsInvalidAnalysisIdInResponse()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult { AnalysisId = "not-a-guid" }));

        await Assert.ThrowsAsync<TransactionAnalysisException>(() =>
            CreateClient(invoker).AnalyseAsync(AnalysisId, []));
    }

    [Fact]
    public async Task Analyse_WrapsGrpcFailure()
    {
        var invoker = new StubCallInvoker(Task.FromException<Proto.AnalysisResult>(
            new RpcException(new Status(StatusCode.Unavailable, "connection refused"))));

        var exception = await Assert.ThrowsAsync<TransactionAnalysisException>(() =>
            CreateClient(invoker).AnalyseAsync(AnalysisId, []));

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
            CreateClient(invoker).AnalyseAsync(AnalysisId, []));

        Assert.Equal(expected, exception.Failure);
    }

    [Fact]
    public async Task Analyse_RejectsResultForDifferentAnalysisId()
    {
        var invoker = new StubCallInvoker(Task.FromResult(new Proto.AnalysisResult { AnalysisId = Guid.NewGuid().ToString() }));

        var exception = await Assert.ThrowsAsync<TransactionAnalysisException>(() =>
            CreateClient(invoker).AnalyseAsync(AnalysisId, []));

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
            CreateClient(invoker).AnalyseAsync(AnalysisId, [], cancellation.Token));
    }

    private static GrpcTransactionAnalysisClient CreateClient(StubCallInvoker invoker) => new(
        new Proto.TransactionAnalysisService.TransactionAnalysisServiceClient(invoker),
        Options.Create(new AnalysisServiceOptions()),
        TimeProvider.System);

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
