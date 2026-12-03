using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayFlow.Application.Abstractions;
using PayFlow.Infrastructure.Authentication;
using PayFlow.Infrastructure.Caching;
using PayFlow.Infrastructure.Identity;
using PayFlow.Infrastructure.Persistence;
using PayFlow.Infrastructure.Persistence.Repositories;
using PayFlow.Infrastructure.Services;
using StackExchange.Redis;

namespace PayFlow.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers Infrastructure services using dynamic configuration (supports test overrides).</summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<PayFlowDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString("PayFlowDb")
                ?? throw new InvalidOperationException("Connection string 'PayFlowDb' is not configured.");
            options.UseNpgsql(connectionString);
        });

        services.AddDbContext<PayFlowReadDbContext>((sp, options) =>
        {
            var cfg = sp.GetRequiredService<IConfiguration>();
            var replicaConnectionString = cfg.GetConnectionString("PayFlowReadReplica");
            var target = !string.IsNullOrWhiteSpace(replicaConnectionString)
                ? replicaConnectionString
                : cfg.GetConnectionString("PayFlowDb")
                    ?? throw new InvalidOperationException("Connection string 'PayFlowDb' is not configured.");
            options.UseNpgsql(target)
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        });

        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName);

        services.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var redisConnection = sp.GetRequiredService<IConfiguration>().GetConnectionString("Redis") ?? "localhost:6379";
            var options = ConfigurationOptions.Parse(redisConnection);
            options.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(options);
        });

        services.AddOptions<WalletCacheOptions>()
            .BindConfiguration(WalletCacheOptions.SectionName);
        services.AddSingleton<IWalletBalanceCache, RedisWalletBalanceCache>();

        return services.AddCoreInfrastructure();
    }

    /// <summary>Registers Infrastructure services with explicit connection string and JWT options.</summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string connectionString,
        JwtOptions jwtOptions)
    {
        services.AddDbContext<PayFlowDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContext<PayFlowReadDbContext>(options =>
            options.UseNpgsql(connectionString).UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
        services.AddSingleton(Options.Create(jwtOptions));

        return services.AddCoreInfrastructure();
    }

    private static IServiceCollection AddCoreInfrastructure(this IServiceCollection services)
    {
        // One set per request (they share that request's DbContext and transaction).
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<ITransferRepository, TransferRepository>();
        services.AddScoped<IIdempotencyRepository, IdempotencyRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // No state, so one shared instance is fine.
        services.AddSingleton<IIdGenerator, GuidV7IdGenerator>();
        services.AddSingleton(TimeProvider.System);

        // Accounts and passwords (ASP.NET Core Identity, without the cookie/UI parts).
        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<PayFlowDbContext>();

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddSingleton<ITokenService, JwtTokenService>();

        return services;
    }
}
