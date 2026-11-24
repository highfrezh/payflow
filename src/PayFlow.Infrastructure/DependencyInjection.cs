using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PayFlow.Infrastructure.Persistence;

namespace PayFlow.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers everything the Infrastructure layer provides. Called once from Program.cs.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<PayFlowDbContext>(options => options.UseNpgsql(connectionString));

        return services;
    }
}