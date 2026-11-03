using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Retention;

public sealed class StoreOperationalPurgeStateConfiguration : IEntityTypeConfiguration<StoreOperationalPurgeState>
{
    public void Configure(EntityTypeBuilder<StoreOperationalPurgeState> entity)
    {
        entity.ToTable("StoreOperationalPurgeStates");
        entity.HasKey(s => s.StoreId);

        entity.Property(s => s.LastCompletedStep).HasMaxLength(128);
        entity.Property(s => s.CountsJson).HasColumnType("jsonb");
        entity.Property(s => s.Status).HasConversion<int>();

        // #1143 / Reviewer M1+L3: episode identity + export are DEFINER-only. Ignore on UPDATE
        // so a tracked RearmForNewEpisode / MarkExportCompleted cannot silently rebind or forge
        // while other columns update. App role has no INSERT/UPDATE at all (Security P2);
        // processor persists Status/checkpoint/auth via purge_state_transition instead of EF.
        IgnoreAfterSave(entity.Property(s => s.SuspendedAt));
        IgnoreAfterSave(entity.Property(s => s.PurgeEligibleAt));
        IgnoreAfterSave(entity.Property(s => s.ExportCompletedAt));
        IgnoreAfterSave(entity.Property(s => s.CreatedAt));

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(s => s.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasIndex(s => new { s.Status, s.PurgeEligibleAt })
            .HasDatabaseName("IX_StoreOperationalPurgeStates_Status_PurgeEligibleAt");
    }

    private static void IgnoreAfterSave(PropertyBuilder property) =>
        property.Metadata.SetAfterSaveBehavior(
            Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
}
