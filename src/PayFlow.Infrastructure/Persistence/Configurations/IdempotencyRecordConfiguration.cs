using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayFlow.Application.Idempotency;
using PayFlow.Domain.Entities;

namespace PayFlow.Infrastructure.Persistence.Configurations;

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records");

        builder.HasKey(record => record.Id);

        builder.Property(record => record.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(record => record.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(record => record.Key).HasColumnName("idempotency_key").HasMaxLength(100).IsRequired();
        builder.Property(record => record.RequestHash).HasColumnName("request_hash").HasMaxLength(64).IsRequired();
        builder.Property(record => record.TransferId).HasColumnName("transfer_id");
        builder.Property(record => record.ResponseBody).HasColumnName("response_body");
        builder.Property(record => record.CreatedAt).HasColumnName("created_at").IsRequired();

        // The rule that makes idempotency safe: a user can have each key only once, enforced by the database itself.
        builder.HasIndex(record => new { record.UserId, record.Key })
            .IsUnique()
            .HasDatabaseName("ux_idempotency_records_user_id_key");

        builder.HasOne<Transfer>().WithMany()
            .HasForeignKey(record => record.TransferId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}