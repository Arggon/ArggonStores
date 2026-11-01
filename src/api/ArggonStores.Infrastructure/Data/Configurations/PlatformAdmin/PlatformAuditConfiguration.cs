using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.PlatformAdmin;

public sealed class PlatformAuditConfiguration : IEntityTypeConfiguration<PlatformAudit>
{
    public void Configure(EntityTypeBuilder<PlatformAudit> builder)
    {
        builder.ToTable("PlatformAudits");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AtUtc).IsRequired();
        builder.Property(x => x.ActorOid).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ActorTid).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(128).IsRequired();
        builder.Property(x => x.ResourceType).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ResourceId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.AmrSummary).HasMaxLength(128);
        builder.Property(x => x.AcrsSummary).HasMaxLength(256);
        builder.Property(x => x.Reason).HasMaxLength(512).IsRequired();
        builder.Property(x => x.CorrelationId).IsRequired();
        builder.Property(x => x.BeforeJson).HasColumnType("jsonb");
        builder.Property(x => x.AfterJson).HasColumnType("jsonb");
        builder.HasIndex(x => x.AtUtc).HasDatabaseName("IX_PlatformAudits_AtUtc");
        builder.HasIndex(x => x.ActorOid).HasDatabaseName("IX_PlatformAudits_ActorOid");
        builder.HasIndex(x => x.ActorTid).HasDatabaseName("IX_PlatformAudits_ActorTid");
        builder.HasIndex(x => x.CorrelationId).HasDatabaseName("IX_PlatformAudits_CorrelationId");
        builder.HasIndex(x => new { x.ResourceType, x.ResourceId, x.AtUtc })
            .HasDatabaseName("IX_PlatformAudits_Resource_AtUtc");
    }
}
