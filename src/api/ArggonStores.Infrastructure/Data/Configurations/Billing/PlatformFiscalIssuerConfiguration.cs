using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class PlatformFiscalIssuerConfiguration : IEntityTypeConfiguration<PlatformFiscalIssuer>
{
    public void Configure(EntityTypeBuilder<PlatformFiscalIssuer> entity)
    {
        entity.ToTable("PlatformFiscalIssuers", tbl =>
        {
            tbl.HasCheckConstraint(
                "CK_PlatformFiscalIssuers_DistinctPointOfSale",
                "\"ManualPointOfSale\" <> \"AutomatedRecePointOfSale\"");
        });
        entity.HasKey(i => i.Id);
        entity.Property<uint>("xmin").IsRowVersion();

        entity.Property(i => i.Code).IsRequired().HasMaxLength(64);
        entity.Property(i => i.Cuit).IsRequired().HasMaxLength(11);
        entity.Property(i => i.LegalName).IsRequired().HasMaxLength(256);
        entity.Property(i => i.IvaCondition).IsRequired().HasMaxLength(32);
        entity.Property(i => i.DefaultInvoiceLetter).IsRequired().HasMaxLength(1);
        entity.Property(i => i.Environment).IsRequired().HasMaxLength(32);
        entity.Property(i => i.IssuingMode).IsRequired().HasMaxLength(64);
        entity.Property(i => i.KeyVaultCertName).HasMaxLength(128);
        entity.Property(i => i.KeyVaultCertVersion).HasMaxLength(64);

        entity.HasIndex(i => i.Code)
            .IsUnique()
            .HasDatabaseName("UQ_PlatformFiscalIssuers_Code");

        // At most one active issuer per Environment (design-974 §8.1).
        entity.HasIndex(i => i.Environment)
            .IsUnique()
            .HasFilter("\"IsActive\" = TRUE")
            .HasDatabaseName("UQ_PlatformFiscalIssuers_ActivePerEnvironment");
    }
}
