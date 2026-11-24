using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayFlow.Domain.Entities;

namespace PayFlow.Infrastructure.Persistence.Configurations;

public sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("ledger_entries", table =>
        {
            table.HasCheckConstraint("ck_ledger_entries_amount_positive", "amount_kobo > 0");
        });

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entry => entry.TransferId).HasColumnName("transfer_id").IsRequired();
        builder.Property(entry => entry.WalletId).HasColumnName("wallet_id").IsRequired();
        builder.Property(entry => entry.Type).HasColumnName("direction").HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(entry => entry.Amount).HasColumnName("amount_kobo").IsRequired();
        builder.Property(entry => entry.BalanceAfter).HasColumnName("balance_after_kobo").IsRequired();
        builder.Property(entry => entry.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasOne<Wallet>().WithMany()
            .HasForeignKey(entry => entry.WalletId)
            .OnDelete(DeleteBehavior.Restrict);

        // Newest entries first for a wallet's statement.
        builder.HasIndex(entry => new { entry.WalletId, entry.CreatedAt })
            .IsDescending(false, true)
            .HasDatabaseName("ix_ledger_entries_wallet_id_created_at");
    }
}