using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class EmailSendRecordConfiguration : IEntityTypeConfiguration<EmailSendRecord>
{
    public void Configure(EntityTypeBuilder<EmailSendRecord> entity)
    {
        entity.ToTable("EmailSendRecords", t =>
        {
            t.HasCheckConstraint(
                "CK_EmailSendRecords_Status",
                $"\"Status\" IN ('{EmailSendRecord.StatusSucceeded}','{EmailSendRecord.StatusFailed}','{EmailSendRecord.StatusUnknown}')");
        });
        entity.HasKey(e => e.Id);

        entity.Property(e => e.IdempotencyKey).IsRequired().HasMaxLength(EmailSendRecord.IdempotencyKeyMaxLength);
        entity.Property(e => e.MessageType).IsRequired().HasMaxLength(EmailSendRecord.MessageTypeMaxLength);
        entity.Property(e => e.MaskedTo).IsRequired().HasMaxLength(EmailSendRecord.MaskedToMaxLength);
        entity.Property(e => e.Status).IsRequired().HasMaxLength(EmailSendRecord.StatusMaxLength);
        entity.Property(e => e.ProviderMessageId).HasMaxLength(EmailSendRecord.ProviderMessageIdMaxLength);
        entity.Property(e => e.ErrorCode).HasMaxLength(EmailSendRecord.ErrorCodeMaxLength);
        entity.Property(e => e.CreatedAt).IsRequired();
        entity.Property(e => e.UpdatedAt).IsRequired();

        entity.HasIndex(e => new { e.StoreId, e.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("UQ_EmailSendRecords_Store_IdempotencyKey");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(e => e.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
