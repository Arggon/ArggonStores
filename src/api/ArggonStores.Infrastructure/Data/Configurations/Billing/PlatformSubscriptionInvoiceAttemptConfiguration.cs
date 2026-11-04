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
        });
        entity.HasKey(a => a.Id);
        entity.Property(a => a.Outcome).HasConversion<int>();
        entity.Property(a => a.ArcaRequestXml).HasColumnType("text");
        entity.Property(a => a.ArcaResponseXml).HasColumnType("text");
        entity.Property(a => a.ConsultResponseXml).HasColumnType("text");
        entity.Property(a => a.Notes).HasMaxLength(2048);

        entity.HasIndex(a => a.InvoiceId)
            .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_InvoiceId");
        entity.HasIndex(a => a.StoreId)
            .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_StoreId");
        entity.HasIndex(a => a.CreatedAt)
            .HasDatabaseName("IX_PlatformSubscriptionInvoiceAttempts_CreatedAt");

        entity.HasOne<PlatformSubscriptionInvoice>()
            .WithMany()
            .HasForeignKey(a => a.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();

        entity.HasOne<Store>()
            .WithMany()
            .HasForeignKey(a => a.StoreId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
