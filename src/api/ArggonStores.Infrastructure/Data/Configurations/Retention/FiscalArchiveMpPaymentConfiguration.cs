using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Retention;

public sealed class FiscalArchiveMpPaymentConfiguration : IEntityTypeConfiguration<FiscalArchiveMpPayment>
{
    public void Configure(EntityTypeBuilder<FiscalArchiveMpPayment> entity)
    {
        entity.ToTable("FiscalArchiveMpPayments");
        entity.HasKey(p => p.Id);
        entity.Property(p => p.Provider).IsRequired().HasMaxLength(64);
        entity.Property(p => p.ProviderPaymentId).HasMaxLength(128);
        entity.Property(p => p.ProviderReference).HasMaxLength(128);
        entity.Property(p => p.Amount).HasColumnType("numeric(18,2)");
        entity.Property(p => p.RefundedAmount).HasColumnType("numeric(18,2)");
        entity.Property(p => p.Status).HasConversion<string>().HasMaxLength(32);
        entity.Property(p => p.StoreCuit).HasMaxLength(11);
        entity.Property(p => p.StoreLegalName).HasMaxLength(200);
        entity.Property(p => p.StoreBillingAddress).HasMaxLength(500);

        entity.HasIndex(p => p.SourcePaymentTransactionId)
            .IsUnique()
            .HasFilter("\"SourcePaymentTransactionId\" IS NOT NULL")
            .HasDatabaseName("UQ_FiscalArchiveMpPayments_SourcePaymentTransactionId");

        entity.HasIndex(p => new { p.StoreId, p.RetainUntil })
            .HasDatabaseName("IX_FiscalArchiveMpPayments_StoreId_RetainUntil");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(p => p.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
