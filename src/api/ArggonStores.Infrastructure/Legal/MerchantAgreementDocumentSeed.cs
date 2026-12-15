using System.Text;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArggonStores.Infrastructure.Legal;

internal static class MerchantAgreementDocumentSeed
{
    public static void InsertDraft744(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-10-28-draft-744"), new(2026, 10, 28, 15, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertDraft1017Terms(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-10-29-draft-1017", MerchantAgreementDocumentType.Terms), new(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertDraft2Dpa(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-10-31-draft-2", MerchantAgreementDocumentType.Dpa), new(2026, 10, 31, 15, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertDpaDraft3(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-11-12-draft-3", MerchantAgreementDocumentType.Dpa), new(2026, 11, 12, 15, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertDpaDraft4(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-11-13-draft-4", MerchantAgreementDocumentType.Dpa), new(2026, 11, 13, 15, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertDpaDraft5(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-11-24-draft-5", MerchantAgreementDocumentType.Dpa), new(2026, 11, 24, 15, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertDpaDraft6(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-12-05-draft-6", MerchantAgreementDocumentType.Dpa), new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertDpa20261211(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-12-11", MerchantAgreementDocumentType.Dpa), new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertDpa20261215(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-12-15", MerchantAgreementDocumentType.Dpa), new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertTermsDraft4(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-11-14-draft-4", MerchantAgreementDocumentType.Terms), new(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertDraft3Terms(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-11-02-draft-3", MerchantAgreementDocumentType.Terms), new(2026, 11, 2, 15, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertTermsDraft5(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-12-05-draft-5", MerchantAgreementDocumentType.Terms), new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), migrationBuilder);

    public static void InsertTerms20261211(MigrationBuilder migrationBuilder) =>
        InsertPublished(PublishedManifest.ReadEmbedded("2026-12-11", MerchantAgreementDocumentType.Terms), new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc), migrationBuilder);

    private static void InsertPublished(IReadOnlyList<PublishedLegalText> rows, DateTime publishedAtUtc, MigrationBuilder migrationBuilder)
    {
        foreach (var row in rows)
        {
            var bytes = PublishedManifest.ReadEmbeddedFile(row.File);
            var actual = MerchantAgreementDocument.ComputeSha256Hex(bytes);
            if (!string.Equals(actual, row.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Embedded snapshot {row.File} SHA-256 is {actual}, expected {row.Sha256}.");
            }

            migrationBuilder.InsertData(
                table: "MerchantAgreementDocuments",
                columns: ["Id", "DocumentType", "Version", "Locale", "Sha256", "BodyText", "PublishedAtUtc"],
                values: [row.Id, row.DocumentType, row.Version, row.Locale, row.Sha256, Encoding.UTF8.GetString(bytes), publishedAtUtc]);
        }
    }
}
