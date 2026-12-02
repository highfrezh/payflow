using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using PayFlow.Api.Contracts;
using Xunit;

namespace PayFlow.IntegrationTests;

public sealed class WalletCacheIntegrationTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private const string AdminEmail = "admin@payflow.test";
    private const string AdminPassword = "AdminPassword123";

    private WebApplicationFactory<Program> CreateFactory(string keyPrefix) =>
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
                    ["Admin:Email"] = AdminEmail,
                    ["Admin:Password"] = AdminPassword,
                    ["WalletCache:Enabled"] = "true",
                    ["WalletCache:TtlSeconds"] = "30",
                    ["WalletCache:KeyPrefix"] = keyPrefix
                });
            });
        });

    [Fact]
    public async Task Balance_reads_hit_redis_cache_and_invalidate_after_deposit_and_transfer()
    {
        var keyPrefix = $"cache-test-{Guid.NewGuid():N}";
        await using var factory = CreateFactory(keyPrefix);

        var aliceEmail = $"alice-{Guid.NewGuid():N}@payflow.test";
        var bobEmail = $"bob-{Guid.NewGuid():N}@payflow.test";
        const string password = "UserPassword123";

        using var anonClient = factory.CreateClient();
        var adminLogin = await (await anonClient.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(AdminEmail, AdminPassword))).Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(adminLogin);

        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.AccessToken);

        var (aliceClient, aliceWalletId) = await RegisterLoginAndCreateWalletAsync(factory, anonClient, aliceEmail, password);
        var (bobClient, bobWalletId) = await RegisterLoginAndCreateWalletAsync(factory, anonClient, bobEmail, password);

        using (aliceClient)
        using (bobClient)
        {
            // 1. First read: MISS, second read: HIT
            var miss1 = await aliceClient.GetAsync("/api/wallets/me");
            Assert.Equal(HttpStatusCode.OK, miss1.StatusCode);
            Assert.Equal("MISS", miss1.Headers.GetValues("X-Cache").Single());

            var hit1 = await aliceClient.GetAsync("/api/wallets/me");
            Assert.Equal(HttpStatusCode.OK, hit1.StatusCode);
            Assert.Equal("HIT", hit1.Headers.GetValues("X-Cache").Single());

            // 2. Deposit invalidates Alice's cache -> next read is MISS with new balance (5000)
            using var depMsg = new HttpRequestMessage(HttpMethod.Post, "/api/admin/deposits")
            {
                Content = JsonContent.Create(new DepositRequest(aliceWalletId, 5000m, "NGN"))
            };
            depMsg.Headers.Add("Idempotency-Key", $"dep-cache-{Guid.NewGuid():N}");
            Assert.Equal(HttpStatusCode.OK, (await adminClient.SendAsync(depMsg)).StatusCode);

            var afterDep = await aliceClient.GetAsync("/api/wallets/me");
            Assert.Equal("MISS", afterDep.Headers.GetValues("X-Cache").Single());
            var aliceWalletAfterDep = await afterDep.Content.ReadFromJsonAsync<WalletResponse>();
            Assert.Equal(5000m, aliceWalletAfterDep?.Balance);

            // Warm Bob's cache (0 NGN) before transfer
            var bobMiss = await bobClient.GetAsync("/api/wallets/me");
            Assert.Equal("MISS", bobMiss.Headers.GetValues("X-Cache").Single());
            var bobHit = await bobClient.GetAsync("/api/wallets/me");
            Assert.Equal("HIT", bobHit.Headers.GetValues("X-Cache").Single());

            // 3. Transfer invalidates BOTH Alice and Bob -> both see MISS and updated balances
            using var txMsg = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
            {
                Content = JsonContent.Create(new TransferRequest(bobWalletId, 1200m, "NGN"))
            };
            txMsg.Headers.Add("Idempotency-Key", $"tx-cache-{Guid.NewGuid():N}");
            Assert.Equal(HttpStatusCode.OK, (await aliceClient.SendAsync(txMsg)).StatusCode);

            var aliceAfterTx = await aliceClient.GetAsync("/api/wallets/me");
            Assert.Equal("MISS", aliceAfterTx.Headers.GetValues("X-Cache").Single());
            Assert.Equal(3800m, (await aliceAfterTx.Content.ReadFromJsonAsync<WalletResponse>())?.Balance);

            var bobAfterTx = await bobClient.GetAsync("/api/wallets/me");
            Assert.Equal("MISS", bobAfterTx.Headers.GetValues("X-Cache").Single());
            Assert.Equal(1200m, (await bobAfterTx.Content.ReadFromJsonAsync<WalletResponse>())?.Balance);
        }
    }

    private static async Task<(HttpClient Client, Guid WalletId)> RegisterLoginAndCreateWalletAsync(
        WebApplicationFactory<Program> factory,
        HttpClient anonClient,
        string email,
        string password)
    {
        Assert.Equal(HttpStatusCode.Created,
            (await anonClient.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password))).StatusCode);

        var login = await (await anonClient.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(email, password))).Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        var walletRes = await client.PostAsJsonAsync("/api/wallets", new CreateWalletRequest("NGN"));
        Assert.Equal(HttpStatusCode.Created, walletRes.StatusCode);
        var wallet = await walletRes.Content.ReadFromJsonAsync<WalletResponse>();
        Assert.NotNull(wallet);

        return (client, wallet.Id);
    }
}
