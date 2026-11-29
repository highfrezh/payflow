using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayFlow.Infrastructure.Persistence;
using Xunit;

namespace PayFlow.IntegrationTests;

/// <summary>
/// Creates a brand-new, empty PostgreSQL database for the test run (by applying the real migrations),
/// and deletes it afterwards. Needs the docker-compose PostgreSQL to be running.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    // Matches docker-compose. Change the port here, or set PAYFLOW_TEST_SERVER, if you use another one.
    private const string DefaultServer = "Host=localhost;Port=5433;Username=payflow;Password=payflow_dev_password";

    private readonly string _connectionString;

    public DatabaseFixture()
    {
        var server = Environment.GetEnvironmentVariable("PAYFLOW_TEST_SERVER") ?? DefaultServer;
        _connectionString = $"{server};Database=payflow_test_{Guid.NewGuid():N}";
    }

    public PayFlowDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<PayFlowDbContext>().UseNpgsql(_connectionString).Options);

    public async Task InitializeAsync()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync(); // creates the database and applies every migration
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools(); // idle pooled connections would block the delete

        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
    }
}