using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArggonStores.Infrastructure.Data.Configurations.Billing;

public sealed class PlatformSubscriptionCreditNoteAttemptConfiguration
    : IEntityTypeConfiguration<PlatformSubscriptionCreditNoteAttempt>
{
    public void Configure(EntityTypeBuilder<PlatformSubscriptionCreditNoteAttempt> entity)
    {
        entity.ToTable("PlatformSubscriptionCreditNoteAttempts", tbl =>
        {
            tbl.HasCheckConstraint(
                "CK_PlatformSubCnAtt_CbteNroPos",
                "\"AttemptedCbteNro\" > 0");
            tbl.HasCheckConstraint(
                "CK_PlatformSubCnAtt_ReqXmlMax",
                "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubCnAtt_RespXmlMax",
                "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubCnAtt_ConsultXmlMax",
                "octet_length(COALESCE(\"ConsultResponseXml\", '')) <= 1048576");
            tbl.HasCheckConstraint(
                "CK_PlatformSubCnAtt_RetainUntilOnOrAfterFye",
                "\"RetainUntil\" >= \"FiscalYearEnd\"");
        });
        entity.HasKey(a => a.Id);
        entity.Property(a => a.AttemptKey).IsRequired().HasMaxLength(PlatformSubscriptionCreditNoteAttempt.AttemptKeyMaxLength);
        entity.Property(a => a.Outcome).HasConversion<int>();
        entity.Property(a => a.ReasonCode).HasConversion<int>();
        entity.Property(a => a.ArcaRequestXml).HasColumnType("text");
        entity.Property(a => a.ArcaResponseXml).HasColumnType("text");
        entity.Property(a => a.ConsultResponseXml).HasColumnType("text");
        entity.Property(a => a.LegalHold).IsRequired().HasDefaultValue(false);

        entity.HasIndex(a => new { a.CreditNoteId, a.AttemptKey })
            .IsUnique()
            .HasDatabaseName("UQ_PlatformSubCnAtt_CreditNote_AttemptKey");

        entity.HasIndex(a => a.CreditNoteId)
            .HasDatabaseName("IX_PlatformSubscriptionCreditNoteAttempts_CreditNoteId");
        entity.HasIndex(a => a.StoreId)
            .HasDatabaseName("IX_PlatformSubscriptionCreditNoteAttempts_StoreId");
        entity.HasIndex(a => a.CreatedAt)
            .HasDatabaseName("IX_PlatformSubscriptionCreditNoteAttempts_CreatedAt");
        entity.HasIndex(a => new { a.StoreId, a.RetainUntil })
            .HasDatabaseName("IX_PlatformSubscriptionCreditNoteAttempts_StoreId_RetainUntil");
        entity.HasIndex(a => a.LegalHold)
            .HasDatabaseName("IX_PlatformSubscriptionCreditNoteAttempts_LegalHold");

        entity.HasOne<PlatformSubscriptionCreditNote>()
            .WithMany()
            .HasForeignKey(a => new { a.CreditNoteId, a.StoreId })
            .HasPrincipalKey(c => new { c.Id, c.StoreId })
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(a => a.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
