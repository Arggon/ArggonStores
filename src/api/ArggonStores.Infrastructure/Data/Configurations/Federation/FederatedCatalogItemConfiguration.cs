using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Federation;

public sealed class FederatedCatalogItemConfiguration : IEntityTypeConfiguration<FederatedCatalogItem>
{
    public void Configure(EntityTypeBuilder<FederatedCatalogItem> entity)
    {
        entity.HasKey(x => x.Id);

        entity.Property(x => x.FederatedStoreId)
            .IsRequired();

        entity.Property(x => x.ExternalProductId)
            .IsRequired();

        entity.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(200);

        entity.Property(x => x.Barcode)
            .HasMaxLength(100);

        entity.Property(x => x.UnitType)
            .IsRequired()
            .HasMaxLength(32);

        entity.Property(x => x.Price)
            .HasPrecision(18, 2)
            .IsRequired();

        entity.Property(x => x.Stock)
            .HasPrecision(18, 3)
            .IsRequired();

        entity.Property(x => x.IsActive)
            .IsRequired();

        entity.Property(x => x.UpdatedAtUtc)
            .IsRequired();

        entity.HasIndex(x => new { x.FederatedStoreId, x.ExternalProductId })
            .IsUnique();

        entity.HasIndex(x => x.Barcode)
            .HasFilter("\"Barcode\" IS NOT NULL");

        entity.HasOne(x => x.FederatedStore)
            .WithMany(s => s.CatalogItems)
            .HasForeignKey(x => x.FederatedStoreId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
