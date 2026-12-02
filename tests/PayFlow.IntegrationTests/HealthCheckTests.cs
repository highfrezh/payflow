using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace PayFlow.IntegrationTests;

public sealed class HealthCheckTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:PayFlowDb"] = fixture.ConnectionString,
                    ["Jwt:Issuer"] = "PayFlow",
                    ["Jwt:Audience"] = "PayFlow.Api",
                    ["Jwt:SigningKey"] = "integration-test-signing-key-with-at-least-32-chars",
                    ["Jwt:AccessTokenMinutes"] = "30"
                });
            });
        });

    [Fact]
    public async Task Liveness_endpoint_returns_200_healthy()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", body);
    }

    [Fact]
    public async Task Readiness_endpoint_checks_postgresql_and_returns_structured_json()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("Healthy", doc.RootElement.GetProperty("checks").GetProperty("postgres").GetProperty("status").GetString());
    }
}
