using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PayFlow.Application.Abstractions;

namespace PayFlow.Infrastructure.Identity;

/// <summary>
/// Ensures the Admin role exists and, when configured, provisions the bootstrap Admin account.
/// Reads Admin:Email and Admin:Password from configuration (user-secrets locally, env vars in production).
/// </summary>
public static class AdminSeeder
{
    public const string AdminRole = "Admin";

    public static async Task SeedAsync(
        IServiceProvider services,
        IConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        var roleManager = provider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var ids = provider.GetRequiredService<IIdGenerator>();
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(AdminSeeder));

        await EnsureAdminRoleAsync(roleManager, ids);
        await EnsureAdminUserAsync(userManager, ids, configuration, logger);
    }

    private static async Task EnsureAdminRoleAsync(
        RoleManager<IdentityRole<Guid>> roleManager,
        IIdGenerator ids)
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
                "and dotnet user-secrets set \"Admin:Password\" \"<choose a strong password>\" --project src/PayFlow.Api");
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
