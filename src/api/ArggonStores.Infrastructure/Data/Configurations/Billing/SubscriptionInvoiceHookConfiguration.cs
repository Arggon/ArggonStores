using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class SubscriptionInvoiceHookConfiguration : IEntityTypeConfiguration<SubscriptionInvoiceHook>
{
    public void Configure(EntityTypeBuilder<SubscriptionInvoiceHook> entity)
    {
        entity.ToTable("SubscriptionInvoiceHooks");
        entity.HasKey(h => h.Id);
        entity.Property(h => h.AuthorizedPaymentId).IsRequired().HasMaxLength(128);
        entity.Property(h => h.AmountArs).HasColumnType("numeric(18,2)");
        entity.Property(h => h.Status).HasConversion<int>();
        entity.Property(h => h.LastErrorCode).HasMaxLength(64);
        entity.Property(h => h.ReceptorRequeuedAt);
        entity.Property(h => h.InvoiceDateOverride);

        entity.HasIndex(h => h.AuthorizedPaymentId)
            .IsUnique()
            .HasDatabaseName("UQ_SubscriptionInvoiceHooks_AuthorizedPaymentId");
        entity.HasIndex(h => h.UpdatedAt)
            .HasFilter("\"Status\" = 0")
            .HasDatabaseName("IX_SubscriptionInvoiceHooks_Pending");
        // #1266 ops list/summary read only parked rows, oldest first.
        entity.HasIndex(h => h.CreatedAt)
            .HasFilter("\"Status\" = 3")
            .HasDatabaseName("IX_SubscriptionInvoiceHooks_NeedsReceptor");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(h => h.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<StoreSubscription>()
            .WithMany()
            .HasForeignKey(h => h.StoreSubscriptionId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
