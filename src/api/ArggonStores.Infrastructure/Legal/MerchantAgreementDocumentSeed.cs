using System.Reflection;
using System.Text;
using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArggonStores.Infrastructure.Legal;

/// <summary>
/// Seeds append-only <c>MerchantAgreementDocuments</c> from embedded UTF-8 LF snapshots
/// under <c>Legal/Published/</c>. Hashes are verified against the raw embedded bytes
/// (same digest the runtime and drift test use) so a mismatched resource fails the
/// migration instead of publishing a wrong digest.
/// </summary>
internal static class MerchantAgreementDocumentSeed
{
    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] Draft744 =
    [
        (new Guid("f4e22d01-e0b5-5939-98d5-db9b3d87fdbe"), 1, "es-AR", "2026-10-28-draft-744", "4568fbe09bc31f906fbbdad6cf374acf9e4dc29a21895565051610d5ddfc943e", "es-AR_terms_2026-10-28-draft-744.md"),
        (new Guid("296ade87-10e0-5140-99b3-40b7947e5459"), 2, "es-AR", "2026-10-28-draft-744", "a1acd7301fdf4a594955f0b307a620e154eca215cfa8f7bda0bcfe7d6a72d101", "es-AR_dpa_2026-10-28-draft-744.md"),
        (new Guid("9a1e5050-74f3-58cd-a37b-a87e0269c365"), 1, "en", "2026-10-28-draft-744", "f174e47f314b55b1a769bf296244caae67544b3ce1ed398b977c653b8fc0c102", "en_terms_2026-10-28-draft-744.md"),
        (new Guid("313e690e-3149-5354-b61b-e024bab619c8"), 2, "en", "2026-10-28-draft-744", "f31648cfad4f8cde14b11b36298be745e0f6ff84628e8696703e6e4d73e668e0", "en_dpa_2026-10-28-draft-744.md"),
    ];

    private static readonly DateTime PublishedAtUtc = new(2026, 10, 28, 15, 0, 0, DateTimeKind.Utc);

    public static void InsertDraft744(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in Draft744)
        {
            var resourceName = asm.GetManifestResourceNames()
                .Single(n => n.EndsWith(row.File, StringComparison.Ordinal));
            using var stream = asm.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Missing embedded legal snapshot: {row.File}");
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            var bytes = ms.ToArray();
            var actual = MerchantAgreementDocument.ComputeSha256Hex(bytes);
            if (!string.Equals(actual, row.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Embedded snapshot {row.File} SHA-256 is {actual}, expected {row.Sha256}.");
            }

            // BodyText is the UTF-8 decode of the same bytes we hashed (LF, no BOM).
            var body = Encoding.UTF8.GetString(bytes);

            migrationBuilder.InsertData(
                table: "MerchantAgreementDocuments",
                columns: ["Id", "DocumentType", "Version", "Locale", "Sha256", "BodyText", "PublishedAtUtc"],
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtc]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] Draft1017Terms =
    [
        (new Guid("b44a248b-01f4-5783-b0cc-8dfcac7f3d63"), 1, "es-AR", "2026-10-29-draft-1017", "bf77a76aacede2c7e24cbd3e505efff2fa03ee3db05e27d4fd63d9deb8d5802a", "es-AR_terms_2026-10-29-draft-1017.md"),
        (new Guid("a5221be8-6bcd-5fce-8d9a-646e2db6aa7b"), 1, "en", "2026-10-29-draft-1017", "9f66104ef5251fdd5dde134f7e7c019548b9876e8ee2d0e4b666b1091902a190", "en_terms_2026-10-29-draft-1017.md"),
    ];

    private static readonly DateTime PublishedAtUtc1017 = new(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Append-only Terms bump for #1017 (authority + Legal §5.2 wording). Does not touch draft-744 rows.
    /// </summary>
    public static void InsertDraft1017Terms(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in Draft1017Terms)
        {
            var resourceName = asm.GetManifestResourceNames()
                .Single(n => n.EndsWith(row.File, StringComparison.Ordinal));
            using var stream = asm.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Missing embedded legal snapshot: {row.File}");
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            var bytes = ms.ToArray();
            var actual = MerchantAgreementDocument.ComputeSha256Hex(bytes);
            if (!string.Equals(actual, row.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Embedded snapshot {row.File} SHA-256 is {actual}, expected {row.Sha256}.");
            }

            var body = Encoding.UTF8.GetString(bytes);

            migrationBuilder.InsertData(
                table: "MerchantAgreementDocuments",
                columns: ["Id", "DocumentType", "Version", "Locale", "Sha256", "BodyText", "PublishedAtUtc"],
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtc1017]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] Draft1062Dpa =
    [
        (new Guid("37105ef0-c2d0-5e10-8823-4186ef93570f"), 2, "es-AR", "2026-10-31-draft-1062", "2d521abde8ecaf02cf2bbbbf0379b7790a0f3389101045f437f7ea5d75287e7d", "es-AR_dpa_2026-10-31-draft-1062.md"),
        (new Guid("f86b778d-8107-5840-a741-98db9c6c6261"), 2, "en", "2026-10-31-draft-1062", "c15b9e093618c008c69f0e463233cfc58c6ad0068c7f2231a1eba11cec449887", "en_dpa_2026-10-31-draft-1062.md"),
    ];

    private static readonly DateTime PublishedAtUtc1062 = new(2026, 10, 31, 15, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Append-only DPA bump for #1062 (plain-language Annex A; no issue/TODO/code names). Does not touch draft-744 DPA rows.
    /// </summary>
    public static void InsertDraft1062Dpa(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in Draft1062Dpa)
        {
            var resourceName = asm.GetManifestResourceNames()
                .Single(n => n.EndsWith(row.File, StringComparison.Ordinal));
            using var stream = asm.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Missing embedded legal snapshot: {row.File}");
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            var bytes = ms.ToArray();
            var actual = MerchantAgreementDocument.ComputeSha256Hex(bytes);
            if (!string.Equals(actual, row.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Embedded snapshot {row.File} SHA-256 is {actual}, expected {row.Sha256}.");
            }

            var body = Encoding.UTF8.GetString(bytes);

            migrationBuilder.InsertData(
                table: "MerchantAgreementDocuments",
                columns: ["Id", "DocumentType", "Version", "Locale", "Sha256", "BodyText", "PublishedAtUtc"],
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtc1062]);
        }
    }
}
