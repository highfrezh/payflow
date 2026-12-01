using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayFlow.Infrastructure.Identity;

namespace PayFlow.Infrastructure.Persistence;

/// <summary>
/// Serializes startup database initialization across API instances using a PostgreSQL advisory lock.
/// Applies EF Core migrations when enabled (Development/Testing) and seeds required identity data.
/// </summary>
public static class DatabaseInitializer
{
    private const long StartupAdvisoryLockKey = 847291001L;

    public static async Task InitializeAsync(
        IServiceProvider services,
        IConfiguration configuration,
        bool applyMigrations,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var db = provider.GetRequiredService<PayFlowDbContext>();

        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                $"SELECT pg_advisory_lock({StartupAdvisoryLockKey})",
                cancellationToken);

            try
            {
                if (applyMigrations)
                {
                    await db.Database.MigrateAsync(cancellationToken);
                }

                await AdminSeeder.SeedAsync(provider, configuration, cancellationToken);
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync(
                    $"SELECT pg_advisory_unlock({StartupAdvisoryLockKey})",
                    CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
