using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Federation;

public sealed class FederatedStoreConfiguration : IEntityTypeConfiguration<FederatedStore>
{
    public void Configure(EntityTypeBuilder<FederatedStore> entity)
    {
        entity.HasKey(x => x.Id);

        entity.Property(x => x.InstanceId)
            .IsRequired();

        entity.HasIndex(x => x.InstanceId)
            .IsUnique();

        entity.Property(x => x.StoreName)
            .IsRequired()
            .HasMaxLength(200);

        entity.Property(x => x.Subdomain)
            .IsRequired()
            .HasMaxLength(100);

        entity.Property(x => x.PublicStorefrontUrl)
            .IsRequired()
            .HasMaxLength(500);

        entity.Property(x => x.Address)
            .IsRequired()
            .HasMaxLength(500);

        entity.Property(x => x.Phone)
            .HasMaxLength(50);

        entity.Property(x => x.Email)
            .HasMaxLength(255);

        entity.Property(x => x.Hours)
            .HasMaxLength(200);

        entity.Property(x => x.LogoUrl)
            .HasMaxLength(500);

        entity.Property(x => x.Cuit)
            .HasMaxLength(11);

        entity.Property(x => x.ApiKeyHash)
            .IsRequired()
            .HasMaxLength(64);

        entity.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        entity.Property(x => x.RegisteredAtUtc)
            .IsRequired();

        entity.Property(x => x.LastHeartbeatUtc)
            .IsRequired();

        entity.Property(x => x.UpdatedAtUtc)
            .IsRequired();

        entity.HasIndex(x => new { x.Status, x.LastHeartbeatUtc });
    }
}
