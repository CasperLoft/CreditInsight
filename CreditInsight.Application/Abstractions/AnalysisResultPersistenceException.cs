namespace CreditInsight.Application.Abstractions;

/// <summary>Represents a failure to store an analysis result, without exposing database details.</summary>
public sealed class AnalysisResultPersistenceException(string message, Exception innerException)
    : Exception(message, innerException);
