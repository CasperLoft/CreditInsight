using System.ComponentModel.DataAnnotations;

namespace CreditInsight.Infrastructure.EnableBanking;

public sealed class EnableBankingOptions
{
    public const string SectionName = "EnableBanking";

    [Required]
    public string BaseUrl { get; init; } = "https://api.enablebanking.com/";

    [Required]
    public string CallbackUrl { get; init; } = "";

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

    [Range(1, 90)]
    public int AccessValidDays { get; init; } = 10;

    [Range(1, 365)]
    public int TransactionLookbackDays { get; init; } = 90;
}
