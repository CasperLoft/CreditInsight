using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CreditInsight.Infrastructure.Persistence;

/// <summary>
/// Enables EF tooling to build the model without Aspire running. This connection string has no credentials and is never used at runtime.
/// </summary>
public sealed class CreditInsightDbContextFactory : IDesignTimeDbContextFactory<CreditInsightDbContext>
{
    public CreditInsightDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__CreditInsight")
            ?? "Server=localhost;Database=CreditInsight;Integrated Security=True;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<CreditInsightDbContext>()
            .UseSqlServer(DependencyInjection.ConfigureConnectionString(connectionString))
            .Options;

        return new CreditInsightDbContext(options);
    }
}
