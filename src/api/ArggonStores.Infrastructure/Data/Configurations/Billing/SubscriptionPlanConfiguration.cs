using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class SubscriptionPlanConfiguration : IEntityTypeConfiguration<SubscriptionPlan>
{
    public void Configure(EntityTypeBuilder<SubscriptionPlan> entity)
    {
        entity.ToTable("SubscriptionPlans");
        entity.HasKey(p => p.Id);
        entity.Property(p => p.Code).IsRequired().HasMaxLength(64);
        entity.HasIndex(p => p.Code).IsUnique().HasDatabaseName("UQ_SubscriptionPlans_Code");
        entity.Property(p => p.DisplayName).IsRequired().HasMaxLength(128);
        entity.Property(p => p.Cadence).HasConversion<int>();
        entity.Property(p => p.AmountArs).HasColumnType("numeric(18,2)");
        entity.Property(p => p.Currency).IsRequired().HasMaxLength(3);
        entity.Property(p => p.LimitsJson).HasColumnType("jsonb");
        entity.Property(p => p.VolumeMinArs).HasColumnType("numeric(18,2)");
        entity.Property(p => p.VolumeMaxArs).HasColumnType("numeric(18,2)");
        entity.Property(p => p.MpPreapprovalPlanId).HasMaxLength(128);
        entity.Property(p => p.CreatedAt).IsRequired();
        entity.Property(p => p.UpdatedAt).IsRequired();
    }
}
