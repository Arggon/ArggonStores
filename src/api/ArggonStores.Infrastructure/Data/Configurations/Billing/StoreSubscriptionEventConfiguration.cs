using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class StoreSubscriptionEventConfiguration : IEntityTypeConfiguration<StoreSubscriptionEvent>
{
    public void Configure(EntityTypeBuilder<StoreSubscriptionEvent> entity)
    {
        entity.ToTable("StoreSubscriptionEvents");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.FromStatus).HasConversion<int?>();
        entity.Property(e => e.ToStatus).HasConversion<int>();
        entity.Property(e => e.Reason).IsRequired().HasMaxLength(64);
        entity.Property(e => e.ProviderReference).HasMaxLength(200);
        entity.Property(e => e.PayloadDigest).HasMaxLength(128);
        entity.Property(e => e.CreatedAt).IsRequired();

        entity.HasIndex(e => new { e.StoreSubscriptionId, e.CreatedAt });

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(e => e.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<StoreSubscription>()
            .WithMany()
            .HasForeignKey(e => e.StoreSubscriptionId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
