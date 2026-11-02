using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Retention;

public sealed class StoreLegalHoldEventConfiguration : IEntityTypeConfiguration<StoreLegalHoldEvent>
{
    public void Configure(EntityTypeBuilder<StoreLegalHoldEvent> entity)
    {
        entity.ToTable("StoreLegalHoldEvents");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Action).HasConversion<int>();
        entity.Property(e => e.ReasonCode).HasConversion<int?>();
        entity.Property(e => e.ClearReason).HasMaxLength(128);

        entity.HasIndex(e => new { e.StoreId, e.At })
            .HasDatabaseName("IX_StoreLegalHoldEvents_StoreId_At");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(e => e.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
