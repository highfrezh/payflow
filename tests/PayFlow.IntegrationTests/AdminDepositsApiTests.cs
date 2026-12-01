using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using PayFlow.Api.Contracts;
using Xunit;

namespace PayFlow.IntegrationTests;

public sealed class AdminDepositsApiTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private const string AdminEmail = "admin@payflow.test";
    private const string AdminPassword = "AdminPassword123";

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
                    ["Jwt:AccessTokenMinutes"] = "30",
                    ["Admin:Email"] = AdminEmail,
                    ["Admin:Password"] = AdminPassword
                });
            });
        });

    [Fact]
    public async Task Deposit_requires_admin_role_and_supports_idempotent_replay()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        // 1. Register and sign in as a regular user, and create their wallet.
        var userEmail = $"user-{Guid.NewGuid():N}@payflow.test";
        const string userPassword = "UserPassword123";

        var registerResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(userEmail, userPassword));
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

        var userLoginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(userEmail, userPassword));
        Assert.Equal(HttpStatusCode.OK, userLoginResponse.StatusCode);
        var userLogin = await userLoginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(userLogin);

        using var userClient = factory.CreateClient();
        userClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", userLogin.AccessToken);

        var createWalletResponse = await userClient.PostAsJsonAsync(
            "/api/wallets",
            new CreateWalletRequest("NGN"));
        Assert.Equal(HttpStatusCode.Created, createWalletResponse.StatusCode);
        var wallet = await createWalletResponse.Content.ReadFromJsonAsync<WalletResponse>();
        Assert.NotNull(wallet);

        var depositRequest = new DepositRequest(wallet.Id, 5000m, "NGN");

        // 2. Unauthenticated request -> 401 Unauthorized.
        using var unauthMessage = new HttpRequestMessage(HttpMethod.Post, "/api/admin/deposits")
        {
            Content = JsonContent.Create(depositRequest)
        };
        unauthMessage.Headers.Add("Idempotency-Key", "dep-unauth-001");
        var unauthResponse = await client.SendAsync(unauthMessage);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // 3. Normal authenticated user -> 403 Forbidden.
        using var forbiddenMessage = new HttpRequestMessage(HttpMethod.Post, "/api/admin/deposits")
        {
            Content = JsonContent.Create(depositRequest)
        };
        forbiddenMessage.Headers.Add("Idempotency-Key", "dep-forbidden-001");
        var forbiddenResponse = await userClient.SendAsync(forbiddenMessage);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);

        // 4. Sign in as the seeded Admin user.
        var adminLoginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(AdminEmail, AdminPassword));
        Assert.Equal(HttpStatusCode.OK, adminLoginResponse.StatusCode);
        var adminLogin = await adminLoginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(adminLogin);

        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", adminLogin.AccessToken);

        // 5. Admin deposit -> 200 OK.
        using var depositMessage1 = new HttpRequestMessage(HttpMethod.Post, "/api/admin/deposits")
        {
            Content = JsonContent.Create(depositRequest)
        };
        depositMessage1.Headers.Add("Idempotency-Key", "dep-001");
        var depositResponse1 = await adminClient.SendAsync(depositMessage1);
        Assert.Equal(HttpStatusCode.OK, depositResponse1.StatusCode);
        var firstResult = await depositResponse1.Content.ReadFromJsonAsync<DepositResponse>();
        Assert.NotNull(firstResult);
        Assert.Equal(5000m, firstResult.RecipientBalanceAfter);

        // 6. Repeat with same Idempotency-Key -> 200 OK with the exact same transferId.
        using var depositMessage2 = new HttpRequestMessage(HttpMethod.Post, "/api/admin/deposits")
        {
            Content = JsonContent.Create(depositRequest)
        };
        depositMessage2.Headers.Add("Idempotency-Key", "dep-001");
        var depositResponse2 = await adminClient.SendAsync(depositMessage2);
        Assert.Equal(HttpStatusCode.OK, depositResponse2.StatusCode);
        var secondResult = await depositResponse2.Content.ReadFromJsonAsync<DepositResponse>();
        Assert.NotNull(secondResult);
        Assert.Equal(firstResult.TransferId, secondResult.TransferId);

        // 7. Wallet owner sees credited balance of 5000 (deposited once).
        var myWallet = await userClient.GetFromJsonAsync<WalletResponse>("/api/wallets/me");
        Assert.NotNull(myWallet);
        Assert.Equal(5000m, myWallet.Balance);
    }
}
