using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class SubscriptionCancellationRequestConfiguration
    : IEntityTypeConfiguration<SubscriptionCancellationRequest>
{
    public void Configure(EntityTypeBuilder<SubscriptionCancellationRequest> entity)
    {
        entity.ToTable("SubscriptionCancellationRequests", t =>
        {
            t.HasCheckConstraint(
                "CK_SubscriptionCancellationRequests_Kind",
                $"\"Kind\" IN ('{SubscriptionCancelReasons.Baja}','{SubscriptionCancelReasons.Arrepentimiento}')");
        });
        entity.HasKey(e => e.Id);

        // Data #1175 M2: denormalized-tenant AK so constancia can composite-FK (Id, StoreId).
        entity.HasAlternateKey(e => new { e.Id, e.StoreId })
            .HasName("AK_SubscriptionCancellationRequests_Id_StoreId");

        entity.Property(e => e.Kind).IsRequired().HasMaxLength(SubscriptionCancellationRequest.KindMaxLength);
        entity.Property(e => e.TramiteId).IsRequired().HasMaxLength(SubscriptionCancellationRequest.TramiteIdMaxLength);
        entity.Property(e => e.Note).HasMaxLength(SubscriptionCancellationRequest.NoteMaxLength);
        entity.Property(e => e.MpPreapprovalId).HasMaxLength(128);
        entity.Property(e => e.RequestedAt).IsRequired();
        entity.Property(e => e.HandledAt).IsRequired();
        entity.Property(e => e.HandlingDeadlineAt).IsRequired();

        entity.HasIndex(e => e.TramiteId)
            .IsUnique()
            .HasDatabaseName("UQ_SubscriptionCancellationRequests_TramiteId");

        entity.HasIndex(e => new { e.StoreId, e.Kind, e.RequestedAt })
            .HasDatabaseName("IX_SubscriptionCancellationRequests_Store_Kind_RequestedAt");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(e => e.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        // Data L1: StoreId must match the subscription's StoreId (composite FK).
        entity.HasOne<StoreSubscription>()
            .WithMany()
            .HasForeignKey(e => new { e.StoreSubscriptionId, e.StoreId })
            .HasPrincipalKey(s => new { s.Id, s.StoreId })
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
