using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class SubscriptionChargeRefundAttemptConfiguration
    : IEntityTypeConfiguration<SubscriptionChargeRefundAttempt>
{
    public void Configure(EntityTypeBuilder<SubscriptionChargeRefundAttempt> entity)
    {
        entity.ToTable("SubscriptionChargeRefundAttempts", tbl =>
        {
            tbl.HasCheckConstraint(
                "CK_SubChargeRefundAtt_AmountPos",
                "\"AmountArs\" > 0");
            tbl.HasCheckConstraint(
                "CK_SubChargeRefundAtt_Status",
                "\"Status\" IN (0, 1, 2, 3, 4)");
            tbl.HasCheckConstraint(
                "CK_SubChargeRefundAtt_FailureCountNonNeg",
                "\"FailureCount\" >= 0");
        });
        entity.HasKey(a => a.Id);
        entity.Property(a => a.ProviderPaymentId).IsRequired().HasMaxLength(SubscriptionChargeRefundAttempt.ProviderPaymentIdMaxLength);
        entity.Property(a => a.IdempotencyKey).IsRequired().HasMaxLength(SubscriptionChargeRefundAttempt.IdempotencyKeyMaxLength);
        entity.Property(a => a.AmountArs).HasPrecision(18, 2);
        entity.Property(a => a.Status).HasConversion<int>();
        entity.Property(a => a.MpRefundId).HasMaxLength(SubscriptionChargeRefundAttempt.MpRefundIdMaxLength);
        entity.Property(a => a.ErrorCode).HasMaxLength(SubscriptionChargeRefundAttempt.ErrorCodeMaxLength);
        entity.Property(a => a.FailureCount).IsRequired().HasDefaultValue(0);
        entity.Property(a => a.CreatedAt).IsRequired();
        entity.Property(a => a.UpdatedAt).IsRequired();

        entity.HasIndex(a => a.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("UQ_SubChargeRefundAtt_IdempotencyKey");

        // Succeeded-per-charge unique is created in migration SQL only (EF cannot host two
        // filtered uniques on SubscriptionChargeId — Reviewer low / snapshot drift).
        entity.HasIndex(a => a.SubscriptionChargeId)
            .IsUnique()
            .HasFilter("\"Status\" IN (0, 1, 4)")
            .HasDatabaseName("UQ_SubChargeRefundAtt_Charge_Open");

        // Include Failed (3) so overdue sweep alerts permanent rejections (Legal #1218).
        entity.HasIndex(a => new { a.Status, a.CreatedAt, a.Id })
            .HasDatabaseName("IX_SubChargeRefundAtt_OverdueSweep")
            .HasFilter("\"Status\" IN (0, 1, 3, 4)");

        entity.HasIndex(a => a.StoreId)
            .HasDatabaseName("IX_SubChargeRefundAtt_StoreId");

        entity.HasOne<SubscriptionCharge>()
            .WithMany()
            .HasForeignKey(a => a.SubscriptionChargeId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(a => a.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
