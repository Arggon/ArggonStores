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

        // #1143: app role has no UPDATE on ExportCompletedAt; DEFINER setter writes it.
        // Keep INSERT (NULL) via EF; never emit ExportCompletedAt on UPDATE SaveChanges.
        entity.Property(s => s.ExportCompletedAt)
            .Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(s => s.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasIndex(s => new { s.Status, s.PurgeEligibleAt })
            .HasDatabaseName("IX_StoreOperationalPurgeStates_Status_PurgeEligibleAt");
    }
}
