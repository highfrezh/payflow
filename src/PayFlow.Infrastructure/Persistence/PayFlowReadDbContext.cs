using Microsoft.EntityFrameworkCore;

namespace PayFlow.Infrastructure.Persistence;

/// <summary>
/// Read-only database context routed to the PostgreSQL streaming replica when configured
/// (falling back to the primary connection string when no replica is configured).
/// Used only for lag-tolerant queries such as paged statement history.
/// </summary>
public sealed class PayFlowReadDbContext(DbContextOptions<PayFlowReadDbContext> options)
    : PayFlowDbContextBase(options);
