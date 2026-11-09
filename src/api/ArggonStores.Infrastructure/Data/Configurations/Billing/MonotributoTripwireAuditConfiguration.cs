using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class MonotributoTripwireAuditConfiguration : IEntityTypeConfiguration<MonotributoTripwireAudit>
{
    public void Configure(EntityTypeBuilder<MonotributoTripwireAudit> entity)
    {
        entity.ToTable("MonotributoTripwireAudits");
        entity.HasKey(a => a.Id);

        entity.Property(a => a.Track).IsRequired().HasMaxLength(48);
        entity.Property(a => a.Level).IsRequired().HasMaxLength(16);
        entity.Property(a => a.CapLabel).IsRequired().HasMaxLength(64);
        entity.Property(a => a.CapArs).HasColumnType("numeric(18,2)").IsRequired();
        entity.Property(a => a.MetricValueArs).HasColumnType("numeric(18,2)").IsRequired();
        entity.Property(a => a.Ratio).HasColumnType("numeric(18,6)").IsRequired();
        entity.Property(a => a.IsProjection).IsRequired().HasDefaultValue(false);
        entity.Property(a => a.IsAnnualized).IsRequired().HasDefaultValue(false);
        entity.Property(a => a.CreatedAtUtc).IsRequired();

        entity.HasIndex(a => new { a.EvaluationDateArt, a.Track, a.Level })
            .IsUnique()
            .HasDatabaseName("UQ_MonotributoTripwireAudits_Day_Track_Level");

        entity.HasIndex(a => a.CreatedAtUtc)
            .HasDatabaseName("IX_MonotributoTripwireAudits_CreatedAtUtc");
    }
}
