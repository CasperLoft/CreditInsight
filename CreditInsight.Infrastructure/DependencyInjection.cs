using CreditInsight.Analysis.V1;
using CreditInsight.Application.Abstractions;
using CreditInsight.Infrastructure.Analysis;
using CreditInsight.Infrastructure.Persistence;
using CreditInsight.Infrastructure.RawData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using CreditInsight.Infrastructure.EnableBanking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CreditInsight.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CreditInsight")
            ?? throw new InvalidOperationException("ConnectionStrings:CreditInsight must be configured.");

        services.AddDbContext<CreditInsightDbContext>(options => options.UseSqlServer(ConfigureConnectionString(connectionString)));
        // Requires a BlobServiceClient registration; the API adds it from the AppHost's "blobs" resource.
        services.AddSingleton<IRawProviderDataStore, AzureBlobRawProviderDataStore>();
        services.AddScoped<IAnalysisInputRepository, BlobBackedAnalysisInputRepository>();

        services.AddOptions<RawDataOrphanCleanupOptions>()
            .Bind(configuration.GetSection(RawDataOrphanCleanupOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RawDataOrphanCleanupOptions>, RawDataOrphanCleanupOptionsValidator>();
        services.AddScoped<RawDataOrphanCleaner>();
        services.AddHostedService<RawDataOrphanCleanupService>();
        services.AddScoped<IAnalysisResultRepository, SqlAnalysisResultRepository>();
        services.AddScoped<ITransactionRepository, SqlTransactionRepository>();
        services.AddScoped<IAnalysisCatalog, SqlAnalysisCatalog>();
        services.AddSingleton<ITransactionNormalizer, EnableBankingTransactionNormalizer>();

        services.AddOptions<EnableBankingOptions>()
            .Bind(configuration.GetSection(EnableBankingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IValidateOptions<EnableBankingOptions>, EnableBankingOptionsValidator>();
        services.AddSingleton<IEnableBankingJwtProvider, EnableBankingJwtProvider>();
        services.AddHttpClient<IEnableBankingApiClient, EnableBankingApiClient>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<EnableBankingOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
        });

        services.AddOptions<AnalysisServiceOptions>()
            .Bind(configuration.GetSection(AnalysisServiceOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<AnalysisServiceOptions>, AnalysisServiceOptionsValidator>();
        services.AddGrpcClient<TransactionAnalysisService.TransactionAnalysisServiceClient>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<AnalysisServiceOptions>>().Value;
            client.Address = new Uri(options.Address, UriKind.Absolute);
        });
        services.AddScoped<ITransactionAnalysisClient, GrpcTransactionAnalysisClient>();

        return services;
    }

    internal static string ConfigureConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (builder.DataSource.StartsWith("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
            builder.DataSource.StartsWith("localhost", StringComparison.OrdinalIgnoreCase))
        {
            builder.TrustServerCertificate = true;
        }

        return builder.ConnectionString;
    }
}
