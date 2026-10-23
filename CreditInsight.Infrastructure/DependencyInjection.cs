using CreditInsight.Application.Abstractions;
using CreditInsight.Infrastructure.EnableBanking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CreditInsight.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EnableBankingOptions>()
            .Bind(configuration.GetSection(EnableBankingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IEnableBankingJwtProvider, EnableBankingJwtProvider>();

        return services;
    }
}
