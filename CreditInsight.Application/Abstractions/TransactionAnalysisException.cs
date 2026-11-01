namespace CreditInsight.Application.Abstractions;

/// <summary>Represents a failed call to the analysis service, or a response that could not be used.</summary>
public sealed class TransactionAnalysisException(string message, Exception? innerException = null)
    : Exception(message, innerException);
