using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Retention;

public sealed class FiscalArchiveBillingChargeConfiguration : IEntityTypeConfiguration<FiscalArchiveBillingCharge>
{
    public void Configure(EntityTypeBuilder<FiscalArchiveBillingCharge> entity)
    {
        entity.ToTable("FiscalArchiveBillingCharges");
        entity.HasKey(c => c.Id);
        entity.Property(c => c.AmountArs).HasColumnType("numeric(18,2)");
        entity.Property(c => c.Currency).IsRequired().HasMaxLength(3);
        entity.Property(c => c.ProviderPaymentId).HasMaxLength(128);
        entity.Property(c => c.Status).IsRequired().HasMaxLength(32);
        entity.Property(c => c.StoreCuit).HasMaxLength(11);
        entity.Property(c => c.StoreLegalName).HasMaxLength(200);
        entity.Property(c => c.StoreBillingAddress).HasMaxLength(500);

        entity.HasIndex(c => c.SourceChargeId)
            .IsUnique()
            .HasDatabaseName("UQ_FiscalArchiveBillingCharges_SourceChargeId");

        entity.HasIndex(c => new { c.StoreId, c.RetainUntil })
            .HasDatabaseName("IX_FiscalArchiveBillingCharges_StoreId_RetainUntil");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(c => c.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
