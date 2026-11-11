using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class SubscriptionChargeConfiguration : IEntityTypeConfiguration<SubscriptionCharge>
{
    public void Configure(EntityTypeBuilder<SubscriptionCharge> entity)
    {
        entity.ToTable("SubscriptionCharges");
        entity.HasKey(c => c.Id);
        entity.Property(c => c.AmountArs).HasColumnType("numeric(18,2)");
        entity.Property(c => c.Currency).IsRequired().HasMaxLength(3);
        entity.Property(c => c.ProviderPaymentId).HasMaxLength(128);
        entity.Property(c => c.Status).IsRequired().HasMaxLength(32);
        entity.Property(c => c.RefundPending).IsRequired().HasDefaultValue(false);
        entity.Property(c => c.NcPending).IsRequired().HasDefaultValue(false);
        entity.Property(c => c.Gmv90Ars).HasColumnType("numeric(18,2)");
        entity.Property(c => c.WindowStart);
        entity.Property(c => c.WindowEnd);

        entity.HasIndex(c => c.ProviderPaymentId)
            .IsUnique()
            .HasFilter("\"ProviderPaymentId\" IS NOT NULL")
            .HasDatabaseName("UQ_SubscriptionCharges_ProviderPaymentId");

        // Data #1218: speed ListRefundPendingChargesAsync (RefundPending + Approved keyset).
        entity.HasIndex(c => c.Id)
            .HasDatabaseName("IX_SubscriptionCharges_RefundPendingApproved")
            .HasFilter("\"RefundPending\" = TRUE AND \"Status\" = 'Approved'");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(c => c.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<StoreSubscription>()
            .WithMany()
            .HasForeignKey(c => c.StoreSubscriptionId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<SubscriptionPlan>()
            .WithMany()
            .HasForeignKey(c => c.PlanId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
