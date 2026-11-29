using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PayFlow.Application.Abstractions;
using PayFlow.Infrastructure.Persistence;
using PayFlow.Infrastructure.Persistence.Repositories;
using PayFlow.Infrastructure.Services;

namespace PayFlow.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers everything the Infrastructure layer provides. Called once from Program.cs.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<PayFlowDbContext>(options => options.UseNpgsql(connectionString));

        // One set per request (they share that request's DbContext and transaction).
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<ITransferRepository, TransferRepository>();
        services.AddScoped<IIdempotencyRepository, IdempotencyRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // No state, so one shared instance is fine.
        services.AddSingleton<IIdGenerator, GuidV7IdGenerator>();
        services.AddSingleton(TimeProvider.System);

        return services;
    }
}
