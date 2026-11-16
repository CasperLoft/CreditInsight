namespace CreditInsight.Application.Abstractions;

/// <summary>Represents a failure to store or read an analysis input, without exposing storage details.</summary>
public sealed class AnalysisInputPersistenceException(string message, Exception? innerException = null)
    : Exception(message, innerException);
