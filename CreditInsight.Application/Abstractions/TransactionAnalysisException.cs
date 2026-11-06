namespace CreditInsight.Application.Abstractions;

/// <summary>Represents a failed call to the analysis service, or a response that could not be used.</summary>
public sealed class TransactionAnalysisException(
    TransactionAnalysisFailure failure,
    string message,
    Exception? innerException = null)
    : Exception(message, innerException)
{
    public TransactionAnalysisFailure Failure { get; } = failure;
}

/// <summary>Why an analysis call failed, without tying callers to the transport.</summary>
public enum TransactionAnalysisFailure
{
    /// <summary>Any failure not covered by a more specific value.</summary>
    Failed,
    /// <summary>The analysis service could not be reached.</summary>
    Unavailable,
    /// <summary>The analysis service did not answer before the deadline.</summary>
    TimedOut,
    /// <summary>The analysis service rejected the input, for example because it could not parse the provider JSON.</summary>
    Rejected,
    /// <summary>The analysis service answered with a result that could not be used.</summary>
    InvalidResponse
}
