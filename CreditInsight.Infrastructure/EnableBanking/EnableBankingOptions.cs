using System.ComponentModel.DataAnnotations;

namespace CreditInsight.Infrastructure.EnableBanking;

public sealed class EnableBankingOptions
{
    public const string SectionName = "EnableBanking";

    /// <summary>Application ID from the Enable Banking control panel; used as the JWT "kid".</summary>
    [Required]
    public string ApplicationId { get; init; } = "";

    /// <summary>Path to the RSA private key PEM file. Use this or <see cref="PrivateKeyPem"/>.</summary>
    public string? PrivateKeyPath { get; init; }

    /// <summary>The RSA private key PEM contents. Use this or <see cref="PrivateKeyPath"/>.</summary>
    public string? PrivateKeyPem { get; init; }

    /// <summary>Token lifetime in minutes. Enable Banking allows at most 24 hours.</summary>
    [Range(1, 1440)]
    public int TokenLifetimeMinutes { get; init; } = 60;
}
