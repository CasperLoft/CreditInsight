using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using static CreditInsight.Tests.OpenBankingEndpointsTests;

namespace CreditInsight.Tests;

public sealed class SwaggerUiTests
{
    [Fact]
    public async Task Development_ServesUiConfiguredForOpenApiDocumentContainingResultEndpoint()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.CreateClient();

        var page = await client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("swagger-ui", html);
        var configuration = await client.GetStringAsync("/swagger/index.js");
        Assert.Contains("/openapi/v1.json", configuration);

        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        Assert.True(document.RootElement.GetProperty("paths")
            .GetProperty("/api/analyses/{analysisId}/result").TryGetProperty("get", out _));
    }

    [Fact]
    public async Task Production_DoesNotServeSwaggerUi()
    {
        await using var factory = new OpenBankingWebApplicationFactory();
        using var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production")).CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/swagger/index.html")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/swagger/swagger-initializer.js")).StatusCode);
    }
}
