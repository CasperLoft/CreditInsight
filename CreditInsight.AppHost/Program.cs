using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

// The AppHost can be launched through either `dotnet run` or the Aspire CLI.
// Load its local development secrets explicitly so the sql-password parameter is
// available regardless of the host environment selected by the launch method.
builder.Configuration.AddUserSecrets<Program>(optional: true);

var sqlPassword = builder.AddParameter("sql-password", secret: true);
var database = builder.AddSqlServer("sql", sqlPassword)
    // Keep a stable local port for IDE database tooling (for example, Rider).
    .WithHostPort(1433)
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent)
    .AddDatabase("CreditInsight");

var api = builder.AddProject<Projects.CreditInsight_Api>("api")
    // Enable Banking redirects to this registered, local HTTPS callback URL.
    .WithHttpsEndpoint(port: 7118)
    .WithReference(database)
    .WaitFor(database);

var migrations = api.AddEFMigrations("credit-insight-migrations")
    .WithMigrationsProject("../CreditInsight.Infrastructure/CreditInsight.Infrastructure.csproj")
    .WaitFor(database)
    .RunDatabaseUpdateOnStart();

api.WaitForCompletion(migrations);

builder.Build().Run();
