using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Retention;

public sealed class OperationalPurgeStepAuditConfiguration : IEntityTypeConfiguration<OperationalPurgeStepAudit>
{
    public void Configure(EntityTypeBuilder<OperationalPurgeStepAudit> builder)
    {
        builder.ToTable("OperationalPurgeStepAudits");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.StoreId).IsRequired();
        builder.Property(x => x.Step).HasMaxLength(128).IsRequired();
        builder.Property(x => x.CountsJson).HasColumnType("jsonb");
        builder.Property(x => x.At).IsRequired();
        builder.Property(x => x.ActorOrJobId).HasMaxLength(128).IsRequired();
        builder.Property(x => x.CorrelationId).IsRequired();
        builder.Property(x => x.Success).IsRequired();
        builder.Property(x => x.ErrorCode).HasMaxLength(64);
        builder.Property(x => x.DryRun).IsRequired();
        builder.HasIndex(x => new { x.StoreId, x.At }).HasDatabaseName("IX_OperationalPurgeStepAudits_StoreId_At");
        builder.HasIndex(x => x.CorrelationId).HasDatabaseName("IX_OperationalPurgeStepAudits_CorrelationId");
        builder.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
    }
}
