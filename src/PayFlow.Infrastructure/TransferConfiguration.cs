using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayFlow.Domain.Entities;

namespace PayFlow.Infrastructure.Persistence.Configurations;

public sealed class TransferConfiguration : IEntityTypeConfiguration<Transfer>
{
    public void Configure(EntityTypeBuilder<Transfer> builder)
    {
        builder.ToTable("transfers", table =>
        {
            table.HasCheckConstraint("ck_transfers_amount_positive", "amount_kobo > 0");
            table.HasCheckConstraint("ck_transfers_different_wallets", "source_wallet_id <> destination_wallet_id");
        });

        builder.HasKey(transfer => transfer.Id);

        builder.Property(transfer => transfer.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(transfer => transfer.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(transfer => transfer.SourceWalletId).HasColumnName("source_wallet_id").IsRequired();
        builder.Property(transfer => transfer.DestinationWalletId).HasColumnName("destination_wallet_id").IsRequired();
        builder.Property(transfer => transfer.Amount).HasColumnName("amount_kobo").IsRequired();
        builder.Property(transfer => transfer.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(transfer => transfer.CreatedAt).HasColumnName("created_at").IsRequired();

        // A wallet that has history can never be deleted.
        builder.HasOne<Wallet>().WithMany()
            .HasForeignKey(transfer => transfer.SourceWalletId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Wallet>().WithMany()
            .HasForeignKey(transfer => transfer.DestinationWalletId)
            .OnDelete(DeleteBehavior.Restrict);

        // The transfer owns its ledger entries. EF fills the private list directly.
        builder.HasMany(transfer => transfer.Entries).WithOne()
            .HasForeignKey(entry => entry.TransferId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(transfer => transfer.Entries)
            .HasField("_entries")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // Transaction history lookups.
        builder.HasIndex(transfer => new { transfer.SourceWalletId, transfer.CreatedAt })
            .HasDatabaseName("ix_transfers_source_wallet_id_created_at");
        builder.HasIndex(transfer => new { transfer.DestinationWalletId, transfer.CreatedAt })
            .HasDatabaseName("ix_transfers_destination_wallet_id_created_at");
    }
}