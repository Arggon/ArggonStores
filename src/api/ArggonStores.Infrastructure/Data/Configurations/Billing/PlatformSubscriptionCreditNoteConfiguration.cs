using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class PlatformSubscriptionCreditNoteConfiguration : IEntityTypeConfiguration<PlatformSubscriptionCreditNote>
{
    public void Configure(EntityTypeBuilder<PlatformSubscriptionCreditNote> entity)
    {
        entity.ToTable("PlatformSubscriptionCreditNotes", tbl =>
        {
            tbl.HasCheckConstraint(
                "CK_PlatformSubCN_UnknownRequiresCbteNro",
                "\"Status\" <> 5 OR \"CbteNro\" IS NOT NULL");
            tbl.HasCheckConstraint(
                "CK_PlatformSubCN_NumberedRequireCbteNro",
                "\"Status\" NOT IN (1, 2, 5) OR \"CbteNro\" IS NOT NULL");
            tbl.HasCheckConstraint(
                "CK_PlatformSubCN_LastConsultXmlMax",
                "octet_length(COALESCE(\"LastConsultResponseXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubCN_ArcaRequestXmlMax",
                "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubCN_ArcaResponseXmlMax",
                "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");
        });
        entity.HasKey(n => n.Id);
        entity.HasAlternateKey(n => new { n.Id, n.StoreId })
            .HasName("AK_PlatformSubscriptionCreditNotes_Id_StoreId");
        entity.Property<uint>("xmin").IsRowVersion();

        entity.Property(n => n.Environment).IsRequired().HasMaxLength(32);
        entity.Property(n => n.Reason).HasConversion<int>();
        entity.Property(n => n.ExternalRefundId).HasMaxLength(128);
        entity.Property(n => n.AmountArs).HasColumnType("numeric(18,2)");
        entity.Property(n => n.Currency).IsRequired().HasMaxLength(3);
        entity.Property(n => n.Cae).HasMaxLength(32);
        entity.Property(n => n.QrJson).HasColumnType("text");
        entity.Property(n => n.QrUrl).HasMaxLength(512);
        entity.Property(n => n.PdfBlobUri).HasMaxLength(1024);
        entity.Property(n => n.ArcaResultCode).HasMaxLength(64);
        entity.Property(n => n.Observations).HasMaxLength(2048);
        entity.Property(n => n.ArcaRequestXml).HasColumnType("text");
        entity.Property(n => n.ArcaResponseXml).HasColumnType("text");
        entity.Property(n => n.LastConsultedAt);
        entity.Property(n => n.LastConsultResponseXml).HasColumnType("text");
        entity.Property(n => n.Status).HasConversion<int>();
        entity.Property(n => n.IssuingMode).IsRequired().HasMaxLength(64);
        entity.Property(n => n.LegalHold).IsRequired().HasDefaultValue(false);

        entity.HasIndex(n => n.ExternalRefundId)
            .IsUnique()
            .HasFilter("\"ExternalRefundId\" IS NOT NULL")
            .HasDatabaseName("UQ_PlatformSubscriptionCreditNotes_ExternalRefundId");

        entity.HasIndex(n => new { n.IssuerId, n.Environment, n.PtoVta, n.CbteTipo, n.CbteNro })
            .IsUnique()
            .HasFilter("\"CbteNro\" IS NOT NULL")
            .HasDatabaseName("UQ_PlatformSubscriptionCreditNotes_ArcaNumber");

        entity.HasIndex(n => n.LegalHold)
            .HasDatabaseName("IX_PlatformSubscriptionCreditNotes_LegalHold");

        entity.HasIndex(n => n.StoreId)
            .HasDatabaseName("IX_PlatformSubscriptionCreditNotes_StoreId");

        entity.HasIndex(n => n.OriginalInvoiceId)
            .HasDatabaseName("IX_PlatformSubscriptionCreditNotes_OriginalInvoiceId");

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(n => n.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<PlatformSubscriptionInvoice>()
            .WithMany()
            .HasForeignKey(n => n.OriginalInvoiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<PlatformFiscalIssuer>()
            .WithMany()
            .HasForeignKey(n => n.IssuerId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
