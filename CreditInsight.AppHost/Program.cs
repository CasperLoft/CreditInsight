using Aspire.Hosting.ApplicationModel;

var builder = DistributedApplication.CreateBuilder(args);

var sqlPassword = builder.AddParameter("sql-password", secret: true);
var database = builder.AddSqlServer("sql", sqlPassword)
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent)
    .AddDatabase("CreditInsight");

var api = builder.AddProject<Projects.CreditInsight_Api>("api")
    .WithReference(database)
    .WaitFor(database);

var migrations = api.AddEFMigrations("credit-insight-migrations")
    .WithMigrationsProject("../CreditInsight.Infrastructure/CreditInsight.Infrastructure.csproj")
    .RunDatabaseUpdateOnStart();

api.WaitForCompletion(migrations);

builder.Build().Run();
