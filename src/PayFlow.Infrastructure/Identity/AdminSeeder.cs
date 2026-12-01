using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PayFlow.Application.Abstractions;
using PayFlow.Infrastructure.Persistence;

namespace PayFlow.Infrastructure.Identity;

/// <summary>
/// Applies pending database migrations, ensures the Admin role exists, and provisions the bootstrap Admin account.
/// Uses a PostgreSQL session advisory lock so multiple API instances starting concurrently cannot race.
/// Reads Admin:Email and Admin:Password from configuration (user-secrets locally, env vars in production).
/// </summary>
public static class AdminSeeder
{
    public const string AdminRole = "Admin";
    private const long SeedAdvisoryLockKey = 847291001L;

    public static async Task SeedAsync(
        IServiceProvider services,
        IConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        var db = provider.GetRequiredService<PayFlowDbContext>();
        var roleManager = provider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var ids = provider.GetRequiredService<IIdGenerator>();
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(AdminSeeder));

        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            // Serialize startup migration + seeding across replicas using a PostgreSQL advisory lock.
            await db.Database.ExecuteSqlRawAsync(
                $"SELECT pg_advisory_lock({SeedAdvisoryLockKey})",
                cancellationToken);

            try
            {
                await db.Database.MigrateAsync(cancellationToken);

                await EnsureAdminRoleAsync(roleManager, ids, cancellationToken);
                await EnsureAdminUserAsync(userManager, ids, configuration, logger);
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync(
                    $"SELECT pg_advisory_unlock({SeedAdvisoryLockKey})",
                    CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task EnsureAdminRoleAsync(
        RoleManager<IdentityRole<Guid>> roleManager,
        IIdGenerator ids,
        CancellationToken cancellationToken)
    {
        if (await roleManager.RoleExistsAsync(AdminRole))
        {
            return;
        }

        var roleResult = await roleManager.CreateAsync(new IdentityRole<Guid>(AdminRole) { Id = ids.NewId() });
        if (!roleResult.Succeeded && !await roleManager.RoleExistsAsync(AdminRole))
        {
            throw new InvalidOperationException(
                $"Failed to create '{AdminRole}' role: {FormatErrors(roleResult)}");
        }
    }

    private static async Task EnsureAdminUserAsync(
        UserManager<ApplicationUser> userManager,
        IIdGenerator ids,
        IConfiguration configuration,
        ILogger logger)
    {
        var email = configuration["Admin:Email"];
        var password = configuration["Admin:Password"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning(
                "Admin:Email or Admin:Password is not configured; skipping bootstrap admin user creation. " +
                "Set them with: dotnet user-secrets set \"Admin:Email\" \"admin@payflow.local\" --project src/PayFlow.Api " +
                "and dotnet user-secrets set \"Admin:Password\" \"<strong password>\" --project src/PayFlow.Api");
            return;
        }

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                Id = ids.NewId(),
                UserName = email,
                Email = email,
                EmailConfirmed = true
            };

            var createResult = await userManager.CreateAsync(user, password);
            if (!createResult.Succeeded)
            {
                user = await userManager.FindByEmailAsync(email);
                if (user is null)
                {
                    throw new InvalidOperationException(
                        $"Failed to create bootstrap admin user '{email}': {FormatErrors(createResult)}");
                }
            }
            else
            {
                logger.LogInformation("Created bootstrap admin user {Email}.", email);
            }
        }

        if (!await userManager.IsInRoleAsync(user, AdminRole))
        {
            var addRoleResult = await userManager.AddToRoleAsync(user, AdminRole);
            if (!addRoleResult.Succeeded && !await userManager.IsInRoleAsync(user, AdminRole))
            {
                throw new InvalidOperationException(
                    $"Failed to assign '{AdminRole}' role to '{email}': {FormatErrors(addRoleResult)}");
            }

            logger.LogInformation("Assigned {Role} role to {Email}.", AdminRole, email);
        }
    }

    private static string FormatErrors(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(error => error.Description));
}
