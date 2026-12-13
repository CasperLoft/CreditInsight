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

// Raw Enable Banking responses, one write-once blob per analysis. Azurite runs locally, with no committed
// credentials; deployment provisions a real storage account from the same definition.
var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator(azurite => azurite
        .WithDataVolume()
        .WithLifetime(ContainerLifetime.Persistent));
var blobs = storage.AddBlobs("blobs");
// Must match AzureBlobRawProviderDataStore.ContainerName in Infrastructure.
storage.AddBlobContainer("raw-provider-responses");

// The Java analyser runs through its Maven wrapper, so a JDK 25 must be installed (see CreditInsight.Analyser/README.md).
// The endpoint is not proxied: the analyser listens on 9090 itself and serves gRPC over cleartext HTTP/2.
// The command must be an absolute path: Aspire looks a bare name up on PATH, not in the working directory.
const int analyserPort = 9090;
var analyserDirectory = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "CreditInsight.Analyser"));
var analyser = builder.AddExecutable(
        "analyser",
        Path.Combine(analyserDirectory, OperatingSystem.IsWindows() ? "mvnw.cmd" : "mvnw"),
        analyserDirectory,
        "-q",
        "clean",
        "spring-boot:run")
    .WithHttpEndpoint(port: analyserPort, targetPort: analyserPort, name: "grpc", isProxied: false)
    .WithEnvironment("SPRING_GRPC_SERVER_PORT", analyserPort.ToString());

const int counterpartiesPort = 9091;
var counterpartiesDirectory = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "CreditInsight.Counterparties"));
var counterparties = builder.AddExecutable(
        "counterparties",
        Path.Combine(counterpartiesDirectory, OperatingSystem.IsWindows() ? "mvnw.cmd" : "mvnw"),
        counterpartiesDirectory,
        "-q",
        "clean",
        "spring-boot:run")
    .WithHttpEndpoint(port: counterpartiesPort, targetPort: counterpartiesPort, name: "grpc", isProxied: false)
    .WithEnvironment("SPRING_GRPC_SERVER_PORT", counterpartiesPort.ToString());

// Claude is optional and receives sanitized merchant descriptors when fallback is enabled.
// Do not make an unset secret or model a prerequisite for starting the application.
if (!string.IsNullOrWhiteSpace(builder.Configuration["Parameters:anthropic-api-key"]))
{
    var claudeKey = builder.AddParameter("anthropic-api-key", secret: true);
    counterparties.WithEnvironment("ANTHROPIC_API_KEY", claudeKey);
}
if (!string.IsNullOrWhiteSpace(builder.Configuration["Parameters:counterparties-ai-model"]))
{
    var claudeModel = builder.AddParameter("counterparties-ai-model");
    counterparties.WithEnvironment("COUNTERPARTIES_AI_MODEL", claudeModel);
}

// The Analyser can still return totals and flags while the Counterparties service is starting or unavailable.
analyser.WithEnvironment("COUNTERPARTIES_ADDRESS", counterparties.GetEndpoint("grpc"));
// Enable merchant AI for the local test stack.
analyser.WithEnvironment("COUNTERPARTIES_AI_ENABLED", "true");

var api = builder.AddProject<Projects.CreditInsight_Api>("api")
    // Enable Banking redirects to this registered, local HTTPS callback URL.
    .WithHttpsEndpoint(port: 7118)
    .WithUrlForEndpoint("https", endpoint => new() { Url = "/swagger", DisplayText = "Swagger UI" })
    .WithUrlForEndpoint("https", endpoint => new()
    {
        Url = "/api/open-banking/authorizations?country=DK&aspspName=Nordea",
        DisplayText = "Start sandbox flow (DK, Nordea)"
    })
    .WithReference(database)
    .WithReference(blobs)
    .WithEnvironment("AnalysisService__Address", analyser.GetEndpoint("grpc"))
    .WithEnvironment("AnalysisService__AiFallbackEnabled", "true")
    .WaitFor(database)
    .WaitFor(blobs)
    .WaitFor(analyser);

var migrations = api.AddEFMigrations("credit-insight-migrations")
    .WithMigrationsProject("../CreditInsight.Infrastructure/CreditInsight.Infrastructure.csproj")
    .WaitFor(database)
    .RunDatabaseUpdateOnStart();

api.WaitForCompletion(migrations);

builder.Build().Run();
