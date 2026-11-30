using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayFlow.Domain.Entities;
using PayFlow.Infrastructure.Identity;

namespace PayFlow.Infrastructure.Persistence.Configurations;

public sealed class WalletConfiguration : IEntityTypeConfiguration<Wallet>
{
    public void Configure(EntityTypeBuilder<Wallet> builder)
    {
        builder.ToTable("wallets", table =>
        {
            // Last line of defense: even a bug in the code cannot store a negative balance.
            table.HasCheckConstraint("ck_wallets_balance_non_negative", "balance_kobo >= 0");
        });

        builder.HasKey(wallet => wallet.Id);

        builder.Property(wallet => wallet.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(wallet => wallet.UserId).HasColumnName("user_id");
        builder.Property(wallet => wallet.Currency).HasColumnName("currency").IsRequired();
        builder.Property(wallet => wallet.Balance).HasColumnName("balance_kobo").IsRequired();
        builder.Property(wallet => wallet.IsSystem).HasColumnName("is_system").IsRequired();

        // One wallet per user. The system wallet has no user (NULL), which PostgreSQL allows to repeat.
        builder.HasIndex(wallet => wallet.UserId).IsUnique().HasDatabaseName("ux_wallets_user_id");

        // A wallet must belong to a real account. (The Domain only knows the user id; this link exists only in the database.)
        builder.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(wallet => wallet.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}