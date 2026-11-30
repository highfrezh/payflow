using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Idempotency;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;
using PayFlow.Infrastructure.Identity;
using PayFlow.Infrastructure.Persistence.Converters;

namespace PayFlow.Infrastructure.Persistence;

/// <summary>
/// The whole database. It inherits the ASP.NET Core Identity tables (AspNetUsers, AspNetRoles, ...)
/// and adds PayFlow's own.
/// </summary>
public sealed class PayFlowDbContext(DbContextOptions<PayFlowDbContext> options)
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
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayFlowDbContext).Assembly);
    }
}