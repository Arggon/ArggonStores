using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class SubscriptionConstanciaConfiguration
    : IEntityTypeConfiguration<SubscriptionConstancia>
{
    public void Configure(EntityTypeBuilder<SubscriptionConstancia> entity)
    {
        entity.ToTable("SubscriptionConstancias", t =>
        {
            t.HasCheckConstraint(
                "CK_SubscriptionConstancias_Kind",
                $"\"Kind\" IN ('{SubscriptionCancelReasons.Baja}','{SubscriptionCancelReasons.Arrepentimiento}')");
            // Append-only: channel/status stay at create-time Pending/Pendiente forever.
            t.HasCheckConstraint(
                "CK_SubscriptionConstancias_Channel",
                $"\"Channel\" IN ('{SubscriptionConstancia.ChannelPending}')");
            t.HasCheckConstraint(
                "CK_SubscriptionConstancias_DeliveryStatus",
                $"\"DeliveryStatus\" IN ('{SubscriptionConstancia.DeliveryStatusPending}')");
            // Legal + Data / Architect H2 / QA: RetainUntil on/after ART(CreatedAt)+5y.
            t.HasCheckConstraint(
                "CK_SubscriptionConstancias_RetainUntil_GeCreatedArt",
                """
                "RetainUntil" >= ((("CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date + INTERVAL '5 years')::date)
                """);
        });
        entity.HasKey(e => e.Id);
        // AK for composite FKs from delivery rows (tenant-scoped).
        entity.HasAlternateKey(e => new { e.Id, e.StoreId })
            .HasName("AK_SubscriptionConstancias_Id_StoreId");

        entity.Property(e => e.Kind).IsRequired().HasMaxLength(SubscriptionConstancia.KindMaxLength);
        entity.Property(e => e.TramiteId).IsRequired().HasMaxLength(SubscriptionConstancia.TramiteIdMaxLength);
        entity.Property(e => e.Version).IsRequired().HasDefaultValue(1);
        entity.Property(e => e.Channel).IsRequired().HasMaxLength(SubscriptionConstancia.ChannelMaxLength);
        entity.Property(e => e.DeliveryStatus).IsRequired().HasMaxLength(SubscriptionConstancia.DeliveryStatusMaxLength);
        entity.Property(e => e.ContentBody).IsRequired().HasMaxLength(SubscriptionConstancia.ContentMaxLength);
        entity.Property(e => e.TemplateKey).IsRequired().HasMaxLength(SubscriptionConstancia.TemplateKeyMaxLength);
        entity.Property(e => e.RequestedAt).IsRequired();
        entity.Property(e => e.DueByAt).IsRequired();
        entity.Property(e => e.CreatedAt).IsRequired();
        // #745 B2 / #1184 blocker 7: NULL while an arrepentimiento is pending (no false decision date).
        entity.Property(e => e.DecidedAt).IsRequired(false);
        entity.Property(e => e.EffectiveAt).IsRequired(false);
        entity.Property(e => e.RetainUntil).IsRequired();
        entity.Property(e => e.LegalHold).IsRequired();

        // #1210: append-only versions share CancellationRequestId / TramiteId.
        entity.HasIndex(e => new { e.CancellationRequestId, e.Version })
            .IsUnique()
            .HasDatabaseName("UQ_SubscriptionConstancias_CancellationRequestId_Version");

        entity.HasIndex(e => new { e.TramiteId, e.Version })
            .IsUnique()
            .HasDatabaseName("UQ_SubscriptionConstancias_TramiteId_Version");

        entity.HasIndex(e => e.TramiteId)
            .HasDatabaseName("IX_SubscriptionConstancias_TramiteId");

        // Sweep keyset: DueByAt + Id; delivered exclusion is NOT EXISTS on deliveries.
        // Partial on create-time Pending (column never flips; matches Architect H5 restore).
        entity.HasIndex(e => new { e.DueByAt, e.Id })
            .HasDatabaseName("IX_SubscriptionConstancias_OverdueSweep")
            .HasFilter("\"DeliveryStatus\" = 'Pending'");

        entity.HasIndex(e => new { e.StoreId, e.RetainUntil })
            .HasDatabaseName("IX_SubscriptionConstancias_StoreId_RetainUntil");

        entity.HasIndex(e => e.LegalHold)
            .HasFilter("\"LegalHold\" = TRUE")
            .HasDatabaseName("IX_SubscriptionConstancias_LegalHold");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(e => e.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<StoreSubscription>()
            .WithMany()
            .HasForeignKey(e => new { e.StoreSubscriptionId, e.StoreId })
            .HasPrincipalKey(s => new { s.Id, s.StoreId })
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<SubscriptionCancellationRequest>()
            .WithMany()
            .HasForeignKey(e => new { e.CancellationRequestId, e.StoreId })
            .HasPrincipalKey(r => new { r.Id, r.StoreId })
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
