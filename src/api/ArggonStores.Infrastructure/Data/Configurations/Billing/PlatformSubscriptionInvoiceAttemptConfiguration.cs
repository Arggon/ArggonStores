using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class PlatformSubscriptionInvoiceAttemptConfiguration
    : IEntityTypeConfiguration<PlatformSubscriptionInvoiceAttempt>
{
    public void Configure(EntityTypeBuilder<PlatformSubscriptionInvoiceAttempt> entity)
    {
        entity.ToTable("PlatformSubscriptionInvoiceAttempts", tbl =>
        {
            tbl.HasCheckConstraint(
                "CK_PlatformSubInvAtt_CbteNroPos",
                "\"AttemptedCbteNro\" > 0");
            tbl.HasCheckConstraint(
                "CK_PlatformSubInvAtt_ReqXmlMax",
                "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubInvAtt_RespXmlMax",
                "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubInvAtt_ConsultXmlMax",
                "octet_length(COALESCE(\"ConsultResponseXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubInvAtt_RetainUntilOnOrAfterFye",
                "\"RetainUntil\" >= \"FiscalYearEnd\"");
        });
        entity.HasKey(a => a.Id);
        entity.Property(a => a.AttemptKey).IsRequired().HasMaxLength(PlatformSubscriptionInvoiceAttempt.AttemptKeyMaxLength);
        entity.Property(a => a.Outcome).HasConversion<int>();
        entity.Property(a => a.ReasonCode).HasConversion<int>();
        entity.Property(a => a.ArcaRequestXml).HasColumnType("text");
        entity.Property(a => a.ArcaResponseXml).HasColumnType("text");
        entity.Property(a => a.ConsultResponseXml).HasColumnType("text");
        entity.Property(a => a.LegalHold).IsRequired().HasDefaultValue(false);

        // M2: unique per invoice — writers use ON CONFLICT DO NOTHING (not 23505 catch).
        // Separate from #1168 MP X-Idempotency-Key.
        entity.HasIndex(a => new { a.InvoiceId, a.AttemptKey })
            .IsUnique()
            .HasDatabaseName("UQ_PlatformSubInvAtt_Invoice_AttemptKey");

        // #1188: no single-column InvoiceId index — InvoiceId-leading lookups (FK RESTRICT checks,
        // release trigger) use UQ (InvoiceId, AttemptKey) and the FK-convention (InvoiceId, StoreId)
        // index, matching the credit-note attempts table (#1170).
        entity.HasIndex(a => a.StoreId)
            .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_StoreId");
        entity.HasIndex(a => a.CreatedAt)
            .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_CreatedAt");
        entity.HasIndex(a => new { a.StoreId, a.RetainUntil })
            .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_StoreId_RetainUntil");
        entity.HasIndex(a => a.LegalHold)
            .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_LegalHold");

        // M3: composite FK pins attempt StoreId to the parent invoice's StoreId.
        entity.HasOne<PlatformSubscriptionInvoice>()
            .WithMany()
            .HasForeignKey(a => new { a.InvoiceId, a.StoreId })
            .HasPrincipalKey(i => new { i.Id, i.StoreId })
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(a => a.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
