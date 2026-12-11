using System.Reflection;
using System.Text;
using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArggonStores.Infrastructure.Legal;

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

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] Draft2Dpa =
    [
        (new Guid("d88f4a96-9e5c-52a5-b595-5fbe0aba79c2"), 2, "es-AR", "2026-10-31-draft-2", "73e35f017c10e9a3fccc618c11dc4875625008e864abd59b8c32b10222de7a16", "es-AR_dpa_2026-10-31-draft-2.md"),
        (new Guid("406834b0-722e-5503-a3dc-662edc4e3a09"), 2, "en", "2026-10-31-draft-2", "a75c081f7031098b6490cbb5f2ec87d4ef52538d3794700ac091253333a13069", "en_dpa_2026-10-31-draft-2.md"),
    ];

    private static readonly DateTime PublishedAtUtcDraft2 = new(2026, 10, 31, 15, 0, 0, DateTimeKind.Utc);

    public static void InsertDraft2Dpa(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in Draft2Dpa)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcDraft2]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] DpaDraft3 =
    [
        (new Guid("25335414-5434-4ca5-a488-78b9637f7770"), 2, "es-AR", "2026-11-12-draft-3", "a0f3e92a990b5d3d072e3cc93f5f519e26ff1edaa96dd8991152b42c9e1bde72", "es-AR_dpa_2026-11-12-draft-3.md"),
        (new Guid("df441d39-d8a7-4ef2-9766-285880d78cd9"), 2, "en", "2026-11-12-draft-3", "2a38518d6a050ae58099b75730596d0d0a5718a37bf683b5cec39af95c7fdec6", "en_dpa_2026-11-12-draft-3.md"),
    ];

    private static readonly DateTime PublishedAtUtcDpaDraft3 = new(2026, 11, 12, 15, 0, 0, DateTimeKind.Utc);

    public static void InsertDpaDraft3(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in DpaDraft3)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcDpaDraft3]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] DpaDraft4 =
    [
        (new Guid("9e9fddba-0dca-4966-afdd-7a3850ceb366"), 2, "es-AR", "2026-11-13-draft-4", "9afc2d9200ae1fdb4a119bbd95b7c97c81a30a086392e6acb47856d6a02c2830", "es-AR_dpa_2026-11-13-draft-4.md"),
        (new Guid("11abfa58-1de7-4f2b-90a9-d5f7707bc88e"), 2, "en", "2026-11-13-draft-4", "7a3c6558972debc6a3d3d622f80b79f2a845705fb937c5320f76c80164209f2f", "en_dpa_2026-11-13-draft-4.md"),
    ];

    private static readonly DateTime PublishedAtUtcDpaDraft4 = new(2026, 11, 13, 15, 0, 0, DateTimeKind.Utc);

    public static void InsertDpaDraft4(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in DpaDraft4)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcDpaDraft4]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] DpaDraft5 =
    [
        (new Guid("cf2aecd2-0073-4985-8b8b-cac98c757f88"), 2, "es-AR", "2026-11-24-draft-5", "e066581b59a981982e77c5fd5b217f1d27d5c310317227335dd7819a1112ec49", "es-AR_dpa_2026-11-24-draft-5.md"),
        (new Guid("f884776b-ccd5-41eb-997b-341ae51702d9"), 2, "en", "2026-11-24-draft-5", "69852cb3bdede4288b04f2bee57c9b406c0b13ff803d0f5bf1475a7dd72cbb61", "en_dpa_2026-11-24-draft-5.md"),
    ];

    private static readonly DateTime PublishedAtUtcDpaDraft5 = new(2026, 11, 24, 15, 0, 0, DateTimeKind.Utc);

    public static void InsertDpaDraft5(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in DpaDraft5)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcDpaDraft5]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] DpaDraft6 =
    [
        (new Guid("e5b89c87-daef-4b6f-bd0d-137c6581f4f0"), 2, "es-AR", "2026-12-05-draft-6", "bb382944ef2f3bb782415de3f3fdebae81a8bcbc04dd17da1aad0455203e402a", "es-AR_dpa_2026-12-05-draft-6.md"),
        (new Guid("666ceae8-782d-42c9-a1f1-c92278907a16"), 2, "en", "2026-12-05-draft-6", "d9ebe33dfa4a3948e347318792b36b0a1700e881b40bf9924bbfd2d74584ab2f", "en_dpa_2026-12-05-draft-6.md"),
    ];

    private static readonly DateTime PublishedAtUtcDpaDraft6 = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    public static void InsertDpaDraft6(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in DpaDraft6)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcDpaDraft6]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] Dpa20261211 =
    [
        (new Guid("13247d0a-43ba-4bb2-84a3-29a2f829ee8b"), 2, "es-AR", "2026-12-11", "eb7fc6ae4d7c99dd193d490ba48bf19a76ad5a34be05034f6ae1ba636a4f5ba5", "es-AR_dpa_2026-12-11.md"),
        (new Guid("ba477cd4-9481-4d59-b824-cb08edbaf91a"), 2, "en", "2026-12-11", "844aa60d4c0b866b99b1f44557fab0f439612612979872958ac15e4088c69eff", "en_dpa_2026-12-11.md"),
    ];

    private static readonly DateTime PublishedAtUtcDpa20261211 = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    public static void InsertDpa20261211(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in Dpa20261211)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcDpa20261211]);
        }
    }
    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] TermsDraft4 =
    [
        (new Guid("8afa2c92-6a74-49e2-8476-2aa0585459dc"), 1, "es-AR", "2026-11-14-draft-4", "e0bb7a2bfc555e1fec19cedd877273a390e1877cbd8b84de78eb2b02cd05e36a", "es-AR_terms_2026-11-14-draft-4.md"),
        (new Guid("5512f490-2986-4a45-b867-11fc04b9265a"), 1, "en", "2026-11-14-draft-4", "6519770498c29aa0e98a9e9bb3c52355b5fae67ad8fc3cb06cbea02662d04e48", "en_terms_2026-11-14-draft-4.md"),
    ];

    private static readonly DateTime PublishedAtUtcTermsDraft4 = new(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);

    public static void InsertTermsDraft4(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in TermsDraft4)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcTermsDraft4]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] Draft3Terms =
    [
        (new Guid("29802e00-85ff-598f-9dfd-d898b1b9ffce"), 1, "es-AR", "2026-11-02-draft-3", "e2ce121b45e5a61ac54481c65842a212d2f50e1d745a1f235d859fedc62ec903", "es-AR_terms_2026-11-02-draft-3.md"),
        (new Guid("57a621c0-b1ed-5059-9200-ca4dfb2dd881"), 1, "en", "2026-11-02-draft-3", "e5200f1138d29d4616cda921b2d4196b0b8063f579fa73fc503603a417fb4091", "en_terms_2026-11-02-draft-3.md"),
    ];

    private static readonly DateTime PublishedAtUtcDraft3 = new(2026, 11, 2, 15, 0, 0, DateTimeKind.Utc);

    public static void InsertDraft3Terms(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in Draft3Terms)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcDraft3]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] TermsDraft5 =
    [
        (new Guid("d71080c4-27e7-4495-8f12-dda563e050bc"), 1, "es-AR", "2026-12-05-draft-5", "f1a2ed8d56c1577ade881a1753db9652fa92b704f46a4327dc6e3bd72ac4e23b", "es-AR_terms_2026-12-05-draft-5.md"),
        (new Guid("f8db34ab-3a18-48a3-a4aa-d25dce7b58d0"), 1, "en", "2026-12-05-draft-5", "10eca168720bb782c7691039e6227368db50438ed898abd79b3fb65a1fb1f260", "en_terms_2026-12-05-draft-5.md"),
    ];

    private static readonly DateTime PublishedAtUtcTermsDraft5 = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    public static void InsertTermsDraft5(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in TermsDraft5)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcTermsDraft5]);
        }
    }

    private static readonly (Guid Id, short Type, string Locale, string Version, string Sha256, string File)[] Terms20261211 =
    [
        (new Guid("2516723a-5dd3-4b4f-a09d-2fbfcb584231"), 1, "es-AR", "2026-12-11", "09dc0c8c75b0b82e59ccc4719057551390644f90e5b5de89e38e6af759d12d9c", "es-AR_terms_2026-12-11.md"),
        (new Guid("353fbb44-bb2d-407e-8c83-491492971687"), 1, "en", "2026-12-11", "999eec87c673729973cedfd5d6b289ca24e29b23c8daf55f3f9a6f0eb8103771", "en_terms_2026-12-11.md"),
    ];

    private static readonly DateTime PublishedAtUtcTerms20261211 = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    public static void InsertTerms20261211(MigrationBuilder migrationBuilder)
    {
        var asm = typeof(MerchantAgreementDocumentSeed).Assembly;
        foreach (var row in Terms20261211)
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
                values: [row.Id, row.Type, row.Version, row.Locale, row.Sha256, body, PublishedAtUtcTerms20261211]);
        }
    }
}
