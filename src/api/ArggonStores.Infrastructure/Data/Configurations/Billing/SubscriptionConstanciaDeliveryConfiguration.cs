using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class SubscriptionConstanciaDeliveryConfiguration
    : IEntityTypeConfiguration<SubscriptionConstanciaDelivery>
{
    public void Configure(EntityTypeBuilder<SubscriptionConstanciaDelivery> entity)
    {
        entity.ToTable("SubscriptionConstanciaDeliveries", t =>
        {
            t.HasCheckConstraint(
                "CK_SubscriptionConstanciaDeliveries_Channel",
                $"\"Channel\" IN ('{SubscriptionConstanciaDelivery.ChannelEmail}','{SubscriptionConstanciaDelivery.ChannelMiSuscripcion}')");
            t.HasCheckConstraint(
                "CK_SubscriptionConstanciaDeliveries_Outcome",
                $"\"Outcome\" IN ('{SubscriptionConstanciaDelivery.OutcomeDelivered}','{SubscriptionConstanciaDelivery.OutcomeUnknown}','{SubscriptionConstanciaDelivery.OutcomeFailed}')");
            t.HasCheckConstraint(
                "CK_SubscriptionConstanciaDeliveries_MessageType",
                $"\"MessageType\" IN ('{SubscriptionConstanciaDelivery.MessageTypeAcuse}','{SubscriptionConstanciaDelivery.MessageTypeConstancia}')");
        });
        entity.HasKey(e => e.Id);

        entity.Property(e => e.Channel).IsRequired().HasMaxLength(SubscriptionConstanciaDelivery.ChannelMaxLength);
        entity.Property(e => e.Outcome).IsRequired().HasMaxLength(SubscriptionConstanciaDelivery.OutcomeMaxLength);
        entity.Property(e => e.MessageType).IsRequired().HasMaxLength(SubscriptionConstanciaDelivery.MessageTypeMaxLength);
        entity.Property(e => e.OccurredAt).IsRequired();

        entity.HasOne<SubscriptionConstancia>()
            .WithMany()
            .HasForeignKey(e => new { e.ConstanciaId, e.StoreId })
            .HasPrincipalKey(c => new { c.Id, c.StoreId })
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(e => e.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<EmailSendRecord>()
            .WithMany()
            .HasForeignKey(e => e.EmailSendRecordId)
            .OnDelete(DeleteBehavior.Restrict);

        // At most one Delivered per (constancia, store, message type) — acuse ≠ constancia.
        entity.HasIndex(e => new { e.ConstanciaId, e.StoreId, e.MessageType })
            .IsUnique()
            .HasFilter("\"Outcome\" = 'Delivered'")
            .HasDatabaseName("UQ_SubscriptionConstanciaDeliveries_Delivered");

        entity.HasIndex(e => new { e.ConstanciaId, e.StoreId, e.OccurredAt })
            .HasDatabaseName("IX_SubscriptionConstanciaDeliveries_Constancia_OccurredAt");
    }
}
