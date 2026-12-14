using System.ComponentModel.DataAnnotations;

namespace CreditInsight.Infrastructure.Analysis;

public sealed class AnalysisServiceOptions
{
    public const string SectionName = "AnalysisService";

    /// <summary>gRPC address of the Java analysis service (CreditInsight.Analyser).</summary>
    [Required]
    public string Address { get; init; } = "http://localhost:9090";

    /// <summary>Deadline for one analysis call.</summary>
    [Range(1, 300)]
    public int TimeoutSeconds { get; init; } = 60;

    /// <summary>Enables merchant AI fallback in analysis requests.</summary>
    public bool AiFallbackEnabled { get; init; }
}
