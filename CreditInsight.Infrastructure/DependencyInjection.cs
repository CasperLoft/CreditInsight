using CreditInsight.Application.Abstractions;
using CreditInsight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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

        services.AddDbContext<CreditInsightDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<IAnalysisInputRepository, SqlAnalysisInputRepository>();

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

        return services;
    }
}
