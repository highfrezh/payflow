using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Idempotency;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;
using PayFlow.Infrastructure.Identity;
using PayFlow.Infrastructure.Persistence.Converters;

namespace PayFlow.Infrastructure.Persistence;

/// <summary>Shared EF Core model definition for primary and read-replica contexts.</summary>
public abstract class PayFlowDbContextBase(DbContextOptions options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<Transfer> Transfers => Set<Transfer>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Every Money property becomes a bigint of kobo, every Currency a 3-letter code.
        configurationBuilder.Properties<Money>().HaveConversion<MoneyConverter>();
        configurationBuilder.Properties<Currency>().HaveConversion<CurrencyConverter>().HaveMaxLength(3);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder); // creates the Identity tables. Must come first.

        // Picks up every *Configuration class in this project automatically.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayFlowDbContextBase).Assembly);
    }
}

/// <summary>Primary read-write database context.</summary>
public sealed class PayFlowDbContext(DbContextOptions<PayFlowDbContext> options)
    : PayFlowDbContextBase(options);
