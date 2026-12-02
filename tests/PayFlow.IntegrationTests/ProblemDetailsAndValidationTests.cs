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

public sealed class ProblemDetailsAndValidationTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private WebApplicationFactory<Program> CreateFactory(string environment = "Testing") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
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

    private async Task<(HttpClient Client, Guid WalletId)> CreateAuthenticatedUserWithWalletAsync(
        WebApplicationFactory<Program> factory)
    {
        var email = $"user-{Guid.NewGuid():N}@payflow.test";
        const string password = "UserPassword123";

        using var anonClient = factory.CreateClient();
        var reg = await anonClient.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password));
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);

        var login = await anonClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var tokens = await login.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(tokens);

        var authedClient = factory.CreateClient();
        authedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        var walletRes = await authedClient.PostAsJsonAsync("/api/wallets", new CreateWalletRequest("NGN"));
        Assert.Equal(HttpStatusCode.Created, walletRes.StatusCode);
        var wallet = await walletRes.Content.ReadFromJsonAsync<WalletResponse>();
        Assert.NotNull(wallet);

        return (authedClient, wallet.Id);
    }

    [Fact]
    public async Task Invalid_request_payloads_return_400_validation_problem_details()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var registerRes = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("not-an-email", "short"));
        Assert.Equal(HttpStatusCode.BadRequest, registerRes.StatusCode);
        Assert.Equal("application/problem+json", registerRes.Content.Headers.ContentType?.MediaType);

        var problem = await registerRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.True(problem.Errors.ContainsKey("Email"));
        Assert.True(problem.Errors.ContainsKey("Password"));

        var (userClient, _) = await CreateAuthenticatedUserWithWalletAsync(factory);
        using (userClient)
        {
            using var txMsg = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
            {
                Content = JsonContent.Create(new TransferRequest(Guid.Empty, -50m, "NGN"))
            };
            txMsg.Headers.Add("Idempotency-Key", "bad-tx-001");
            var txRes = await userClient.SendAsync(txMsg);

            Assert.Equal(HttpStatusCode.BadRequest, txRes.StatusCode);
            Assert.Equal("application/problem+json", txRes.Content.Headers.ContentType?.MediaType);
            var txProblem = await txRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
            Assert.NotNull(txProblem);
            Assert.True(txProblem.Errors.ContainsKey("DestinationWalletId"));
            Assert.True(txProblem.Errors.ContainsKey("Amount"));
        }
    }

    [Fact]
    public async Task Unauthenticated_and_forbidden_requests_return_401_and_403_problem_details()
    {
        await using var factory = CreateFactory();
        using var anonClient = factory.CreateClient();

        // 401 Unauthorized as ProblemDetails
        var unauthRes = await anonClient.GetAsync("/api/wallets/me");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);
        Assert.Equal("application/problem+json", unauthRes.Content.Headers.ContentType?.MediaType);
        var unauthProblem = await unauthRes.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(unauthProblem);
        Assert.Equal(401, unauthProblem.Status);
        Assert.True(unauthProblem.Extensions.ContainsKey("traceId"));

        // 403 Forbidden as ProblemDetails
        var (userClient, walletId) = await CreateAuthenticatedUserWithWalletAsync(factory);
        using (userClient)
        {
            using var msg = new HttpRequestMessage(HttpMethod.Post, "/api/admin/deposits")
            {
                Content = JsonContent.Create(new DepositRequest(walletId, 1000m, "NGN"))
            };
            msg.Headers.Add("Idempotency-Key", "dep-403-check");
            var forbiddenRes = await userClient.SendAsync(msg);

            Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);
            Assert.Equal("application/problem+json", forbiddenRes.Content.Headers.ContentType?.MediaType);
            var forbiddenProblem = await forbiddenRes.Content.ReadFromJsonAsync<ProblemDetails>();
            Assert.NotNull(forbiddenProblem);
            Assert.Equal(403, forbiddenProblem.Status);
        }
    }

    [Fact]
    public async Task Duplicate_wallet_returns_409_and_insufficient_funds_returns_422_problem_details()
    {
        await using var factory = CreateFactory();
        var (aliceClient, _) = await CreateAuthenticatedUserWithWalletAsync(factory);
        var (bobClient, bobWalletId) = await CreateAuthenticatedUserWithWalletAsync(factory);

        using (aliceClient)
        using (bobClient)
        {
            // 409 Conflict: second wallet for Alice
            var dupRes = await aliceClient.PostAsJsonAsync("/api/wallets", new CreateWalletRequest("NGN"));
            Assert.Equal(HttpStatusCode.Conflict, dupRes.StatusCode);
            Assert.Equal("application/problem+json", dupRes.Content.Headers.ContentType?.MediaType);
            var dupProblem = await dupRes.Content.ReadFromJsonAsync<ProblemDetails>();
            Assert.NotNull(dupProblem);
            Assert.Equal(409, dupProblem.Status);

            // 422 Unprocessable Entity: Alice has 0 NGN and tries to send 500 NGN
            using var msg = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
            {
                Content = JsonContent.Create(new TransferRequest(bobWalletId, 500m, "NGN"))
            };
            msg.Headers.Add("Idempotency-Key", "tx-422-check");
            var txRes = await aliceClient.SendAsync(msg);

            Assert.Equal(HttpStatusCode.UnprocessableEntity, txRes.StatusCode);
            Assert.Equal("application/problem+json", txRes.Content.Headers.ContentType?.MediaType);
            var txProblem = await txRes.Content.ReadFromJsonAsync<ProblemDetails>();
            Assert.NotNull(txProblem);
            Assert.Equal(422, txProblem.Status);
            Assert.Equal("Insufficient funds", txProblem.Title);
        }
    }

    [Fact]
    public async Task Swagger_and_openapi_endpoints_are_available_in_development()
    {
        await using var factory = CreateFactory("Development");
        using var client = factory.CreateClient();

        var openApiRes = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiRes.StatusCode);

        var swaggerUiRes = await client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, swaggerUiRes.StatusCode);
    }
}
