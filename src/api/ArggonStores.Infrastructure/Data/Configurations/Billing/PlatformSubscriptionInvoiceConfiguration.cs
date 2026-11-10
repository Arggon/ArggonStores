using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class PlatformSubscriptionInvoiceConfiguration : IEntityTypeConfiguration<PlatformSubscriptionInvoice>
{
    public void Configure(EntityTypeBuilder<PlatformSubscriptionInvoice> entity)
    {
        entity.ToTable("PlatformSubscriptionInvoices", tbl =>
        {
            tbl.HasCheckConstraint(
                "CK_PlatformSubInv_UnknownRequiresCbteNro",
                "\"Status\" <> 5 OR \"CbteNro\" IS NOT NULL");
            tbl.HasCheckConstraint(
                "CK_PlatformSubInv_NumberedRequireCbteNro",
                "\"Status\" NOT IN (1, 2, 5) OR \"CbteNro\" IS NOT NULL");
            tbl.HasCheckConstraint(
                "CK_PlatformSubInv_LastConsultXmlMax",
                "octet_length(COALESCE(\"LastConsultResponseXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubInv_ArcaRequestXmlMax",
                "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubInv_ArcaResponseXmlMax",
                "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");
        });
        entity.HasKey(i => i.Id);
        // Parent key for composite FKs that pin child StoreId (#974 M3 / #1036 class).
        entity.HasAlternateKey(i => new { i.Id, i.StoreId })
            .HasName("AK_PlatformSubscriptionInvoices_Id_StoreId");
        entity.Property<uint>("xmin").IsRowVersion();

        entity.Property(i => i.AuthorizedPaymentId).IsRequired().HasMaxLength(128);
        entity.Property(i => i.Environment).IsRequired().HasMaxLength(32);
        entity.Property(i => i.ReceiverDocTipo).IsRequired().HasMaxLength(8);
        entity.Property(i => i.ReceiverDocNro).IsRequired().HasMaxLength(32);
        entity.Property(i => i.ReceiverName).IsRequired().HasMaxLength(256);
        entity.Property(i => i.ReceiverIvaCondition).IsRequired().HasMaxLength(64);
        entity.Property(i => i.CondicionIvaReceptorId);
        entity.Property(i => i.AmountArs).HasColumnType("numeric(18,2)");
        entity.Property(i => i.Currency).IsRequired().HasMaxLength(3);
        entity.Property(i => i.Cae).HasMaxLength(32);
        entity.Property(i => i.QrJson).HasColumnType("text");
        entity.Property(i => i.QrUrl).HasMaxLength(512);
        entity.Property(i => i.PdfBlobUri).HasMaxLength(1024);
        entity.Property(i => i.ArcaResultCode).HasMaxLength(64);
        entity.Property(i => i.Observations).HasMaxLength(2048);
        entity.Property(i => i.ArcaRequestXml).HasColumnType("text");
        entity.Property(i => i.ArcaResponseXml).HasColumnType("text");
        entity.Property(i => i.LastConsultedAt);
        entity.Property(i => i.LastConsultResponseXml).HasColumnType("text");
        entity.Property(i => i.CreditedAmountArs).HasColumnType("numeric(18,2)").IsRequired().HasDefaultValue(0m);
        entity.Property(i => i.Status).HasConversion<int>();
        entity.Property(i => i.IssuingMode).IsRequired().HasMaxLength(64);
        entity.Property(i => i.LegalHold).IsRequired().HasDefaultValue(false);

        entity.HasIndex(i => i.AuthorizedPaymentId)
            .IsUnique()
            .HasDatabaseName("UQ_PlatformSubscriptionInvoices_AuthorizedPaymentId");

        entity.HasIndex(i => i.SubscriptionInvoiceHookId)
            .IsUnique()
            .HasDatabaseName("UQ_PlatformSubscriptionInvoices_SubscriptionInvoiceHookId");

        entity.HasIndex(i => i.SubscriptionChargeId)
            .IsUnique()
            .HasDatabaseName("UQ_PlatformSubscriptionInvoices_SubscriptionChargeId");

        // Partial unique: any row with CbteNro set (incl. Unknown and Rejected-keep-number) holds the ARCA number.
        entity.HasIndex(i => new { i.IssuerId, i.Environment, i.PtoVta, i.CbteTipo, i.CbteNro })
            .IsUnique()
            .HasFilter("\"CbteNro\" IS NOT NULL")
            .HasDatabaseName("UQ_PlatformSubscriptionInvoices_ArcaNumber");

        entity.HasIndex(i => i.LegalHold)
            .HasDatabaseName("IX_PlatformSubscriptionInvoices_LegalHold");

        entity.HasIndex(i => i.StoreId)
            .HasDatabaseName("IX_PlatformSubscriptionInvoices_StoreId");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(i => i.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<StoreSubscription>()
            .WithMany()
            .HasForeignKey(i => i.StoreSubscriptionId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<SubscriptionCharge>()
            .WithMany()
            .HasForeignKey(i => i.SubscriptionChargeId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<SubscriptionInvoiceHook>()
            .WithMany()
            .HasForeignKey(i => i.SubscriptionInvoiceHookId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<PlatformFiscalIssuer>()
            .WithMany()
            .HasForeignKey(i => i.IssuerId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
