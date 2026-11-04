using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class StoreSubscriptionConfiguration : IEntityTypeConfiguration<StoreSubscription>
{
    public void Configure(EntityTypeBuilder<StoreSubscription> entity)
    {
        entity.ToTable("StoreSubscriptions", t =>
        {
            // Status ints: Trial=0 … Cancelled=6
            t.HasCheckConstraint(
                "CK_StoreSubscriptions_Status",
                "\"Status\" IN (0, 1, 2, 3, 4, 5, 6)");
            // AccessMode required iff AwaitingPaymentMethod (2); values EndOfTrialGrace=0, BillingOnly=1
            t.HasCheckConstraint(
                "CK_StoreSubscriptions_AccessMode",
                "(\"Status\" <> 2 AND \"AccessMode\" IS NULL) OR (\"Status\" = 2 AND \"AccessMode\" IN (0, 1))");
        });

        entity.HasKey(s => s.Id);
        // Parent key for composite FKs that pin child StoreId to the subscription row (#745 / #1036 class).
        entity.HasAlternateKey(s => new { s.Id, s.StoreId })
            .HasName("AK_StoreSubscriptions_Id_StoreId");
        entity.Property<uint>("xmin").IsRowVersion();

        entity.Property(s => s.Status).HasConversion<int>();
        entity.Property(s => s.AccessMode).HasConversion<int?>();
        entity.Property(s => s.GraceKind).HasConversion<int?>();
        entity.Property(s => s.ExternalReference).IsRequired().HasMaxLength(128);
        entity.Property(s => s.MpPreapprovalId).HasMaxLength(128);
        entity.Property(s => s.MpPayerId).HasMaxLength(128);
        entity.Property(s => s.MpCardIdLast4).HasMaxLength(4);
        entity.Property(s => s.CancelReason).HasMaxLength(64);
        entity.Property(s => s.VolumeSnapshotArs).HasColumnType("numeric(18,2)");
        entity.Property(s => s.Gmv90Ars).HasColumnType("numeric(18,2)");
        entity.Property(s => s.VolumeWindowStart);
        entity.Property(s => s.VolumeWindowEnd);
        entity.Property(s => s.BandDowngradeStreak).IsRequired().HasDefaultValue(0);
        entity.Property(s => s.BandDowngradeCountedPeriodStart);

        entity.HasIndex(s => s.StoreId).IsUnique().HasDatabaseName("UQ_StoreSubscriptions_StoreId");
        entity.HasIndex(s => s.ExternalReference).IsUnique().HasDatabaseName("UQ_StoreSubscriptions_ExternalReference");
        entity.HasIndex(s => s.MpPreapprovalId)
            .IsUnique()
            .HasFilter("\"MpPreapprovalId\" IS NOT NULL")
            .HasDatabaseName("IX_StoreSubscriptions_MpPreapprovalId");
        // #1003a: candidate sweep Status=Suspended AND SuspendedSince <= now-90d
        // (distinct from #1080 LifecycleSweep on Status/TrialEndsAt). Built CONCURRENTLY
        // in the migration Up; model declares it so snapshot stays aligned.
        entity.HasIndex(s => s.SuspendedSince)
            .HasFilter("\"Status\" = 5")
            .HasDatabaseName("IX_StoreSubscriptions_PurgeEligibility");


        // Expand-only partial index for the gap-job sweep (built CONCURRENTLY in migration).
        // Filter: Trial=0, Awaiting=2, PastDue=3, ReadOnly=4, Suspended=5.
        entity.HasIndex(s => new { s.Status, s.TrialEndsAt })
            .HasFilter("\"Status\" IN (0, 2, 3, 4, 5)")
            .HasDatabaseName("IX_StoreSubscriptions_LifecycleSweep");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(s => s.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<SubscriptionPlan>()
            .WithMany()
            .HasForeignKey(s => s.PlanId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<SubscriptionPlan>()
            .WithMany()
            .HasForeignKey(s => s.SuggestedPlanId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        entity.HasOne<SubscriptionPlan>()
            .WithMany()
            .HasForeignKey(s => s.PendingPlanId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);
    }
}
