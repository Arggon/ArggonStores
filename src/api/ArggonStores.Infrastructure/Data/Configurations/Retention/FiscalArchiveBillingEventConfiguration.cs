using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Retention;

public sealed class FiscalArchiveBillingEventConfiguration : IEntityTypeConfiguration<FiscalArchiveBillingEvent>
{
    public void Configure(EntityTypeBuilder<FiscalArchiveBillingEvent> entity)
    {
        entity.ToTable("FiscalArchiveBillingEvents");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Reason).IsRequired().HasMaxLength(128);
        entity.Property(e => e.ProviderReference).HasMaxLength(128);
        entity.Property(e => e.PayloadDigest).HasMaxLength(128);
        entity.Property(e => e.FromStatus).HasConversion<int?>();
        entity.Property(e => e.ToStatus).HasConversion<int>();
        entity.Property(e => e.StoreCuit).HasMaxLength(11);
        entity.Property(e => e.StoreLegalName).HasMaxLength(200);
        entity.Property(e => e.StoreBillingAddress).HasMaxLength(500);

        entity.HasIndex(e => e.SourceEventId)
            .IsUnique()
            .HasDatabaseName("UQ_FiscalArchiveBillingEvents_SourceEventId");

        entity.HasIndex(e => new { e.StoreId, e.RetainUntil })
            .HasDatabaseName("IX_FiscalArchiveBillingEvents_StoreId_RetainUntil");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(e => e.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
