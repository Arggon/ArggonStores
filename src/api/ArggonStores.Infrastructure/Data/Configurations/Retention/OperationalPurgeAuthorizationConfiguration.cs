using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Retention;

public sealed class OperationalPurgeAuthorizationConfiguration : IEntityTypeConfiguration<OperationalPurgeAuthorization>
{
    public void Configure(EntityTypeBuilder<OperationalPurgeAuthorization> builder)
    {
        builder.ToTable("OperationalPurgeAuthorizations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.ApprovedBy).IsRequired();
        builder.Property(x => x.ApprovedAt).IsRequired();
        builder.Property(x => x.ExpiresAt).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(128).IsRequired();
        builder.Property(x => x.ConsumedAt);
        builder.Property(x => x.RunId);

        builder.HasIndex(x => new { x.StoreId, x.ExpiresAt })
            .HasDatabaseName("IX_OperationalPurgeAuthorizations_StoreId_ExpiresAt");
        builder.HasIndex(x => x.StoreId)
            .HasFilter("\"ConsumedAt\" IS NULL")
            .HasDatabaseName("IX_OperationalPurgeAuthorizations_StoreId_Unconsumed");

        builder.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
    }
}
