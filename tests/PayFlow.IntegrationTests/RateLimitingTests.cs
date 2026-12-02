 using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using PayFlow.Api.Contracts;
using Xunit;

namespace PayFlow.IntegrationTests;

public sealed class RateLimitingTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private WebApplicationFactory<Program> CreateFactory(string algorithm, int permitLimit, int windowSeconds, string keyPrefix) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:PayFlowDb"] = fixture.ConnectionString,
                    ["ConnectionStrings:Redis"] = "localhost:6379",
                    ["Jwt:Issuer"] = "PayFlow",
                    ["Jwt:Audience"] = "PayFlow.Api",
                    ["Jwt:SigningKey"] = "integration-test-signing-key-with-at-least-32-chars",
                    ["Jwt:AccessTokenMinutes"] = "30",
                    ["RateLimiting:Enabled"] = "true",
                    ["RateLimiting:Algorithm"] = algorithm,
                    ["RateLimiting:PermitLimit"] = permitLimit.ToString(),
                    ["RateLimiting:WindowSeconds"] = windowSeconds.ToString(),
                    ["RateLimiting:KeyPrefix"] = keyPrefix
                });
            });
        });

    [Theory]
    [InlineData("SlidingWindow")]
    [InlineData("FixedWindow")]
    public async Task Shared_redis_rate_limit_is_enforced_across_two_api_instances(string algorithm)
    {
        var keyPrefix = $"test-{algorithm}-{Guid.NewGuid():N}";
        const int permitLimit = 5;

        await using var factory1 = CreateFactory(algorithm, permitLimit, 60, keyPrefix);
        await using var factory2 = CreateFactory(algorithm, permitLimit, 60, keyPrefix);
        using var client1 = factory1.CreateClient();
        using var client2 = factory2.CreateClient();

        // Register & login on instance 1 (uses 2 anonymous requests, keyed by ip)
        var email = $"rl-{Guid.NewGuid():N}@payflow.test";
        const string password = "UserPassword123";
        Assert.Equal(HttpStatusCode.Created,
            (await client1.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password))).StatusCode);

        var loginRes = await client1.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var login = await loginRes.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);

        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        // Create wallet (consumes 1 of the authenticated user's 5 permits)
        Assert.Equal(HttpStatusCode.Created,
            (await client1.PostAsJsonAsync("/api/wallets", new CreateWalletRequest("NGN"))).StatusCode);

        // Send 6 more requests alternating between instance 1 and instance 2.
        // Total authenticated requests = 1 + 6 = 7, so 4 of these 6 should succeed (total 5) and 2 should return 429.
        var statuses = new List<HttpStatusCode>();
        HttpResponseMessage? lastRejected = null;

        for (var i = 0; i < 6; i++)
        {
            var client = i % 2 == 0 ? client2 : client1;
            var res = await client.GetAsync("/api/wallets/me");
            statuses.Add(res.StatusCode);
            if (res.StatusCode == HttpStatusCode.TooManyRequests)
            {
                lastRejected = res;
            }
        }

        Assert.Equal(4, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.TooManyRequests));

        Assert.NotNull(lastRejected);
        Assert.Equal("application/problem+json", lastRejected.Content.Headers.ContentType?.MediaType);
        Assert.True(lastRejected.Headers.Contains("Retry-After"));
        Assert.Equal(permitLimit.ToString(), lastRejected.Headers.GetValues("X-RateLimit-Limit").Single());
        Assert.Equal("0", lastRejected.Headers.GetValues("X-RateLimit-Remaining").Single());

        var problem = await lastRejected.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(429, problem.Status);
        Assert.Equal("Too many requests", problem.Title);
    }
}
