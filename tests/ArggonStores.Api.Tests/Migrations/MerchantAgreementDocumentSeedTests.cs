using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Legal;
using ArggonStores.Tests.Common;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

[RequiresUnmigratedDatabase]
public class MerchantAgreementDocumentSeedTests
    : IClassFixture<PostgreSqlDatabaseFixture<MerchantAgreementDocumentSeedTests>>
{
    private static readonly (Guid Id, short DocumentType, string Version, string Locale, string Sha256, DateTime PublishedAtUtc, string File)[] Shipped =
    [
        (new("f4e22d01-e0b5-5939-98d5-db9b3d87fdbe"), 1, "2026-10-28-draft-744", "es-AR", "4568fbe09bc31f906fbbdad6cf374acf9e4dc29a21895565051610d5ddfc943e", Utc(2026, 10, 28, 15), "es-AR_terms_2026-10-28-draft-744.md"),
        (new("296ade87-10e0-5140-99b3-40b7947e5459"), 2, "2026-10-28-draft-744", "es-AR", "a1acd7301fdf4a594955f0b307a620e154eca215cfa8f7bda0bcfe7d6a72d101", Utc(2026, 10, 28, 15), "es-AR_dpa_2026-10-28-draft-744.md"),
        (new("9a1e5050-74f3-58cd-a37b-a87e0269c365"), 1, "2026-10-28-draft-744", "en", "f174e47f314b55b1a769bf296244caae67544b3ce1ed398b977c653b8fc0c102", Utc(2026, 10, 28, 15), "en_terms_2026-10-28-draft-744.md"),
        (new("313e690e-3149-5354-b61b-e024bab619c8"), 2, "2026-10-28-draft-744", "en", "f31648cfad4f8cde14b11b36298be745e0f6ff84628e8696703e6e4d73e668e0", Utc(2026, 10, 28, 15), "en_dpa_2026-10-28-draft-744.md"),
        (new("b44a248b-01f4-5783-b0cc-8dfcac7f3d63"), 1, "2026-10-29-draft-1017", "es-AR", "bf77a76aacede2c7e24cbd3e505efff2fa03ee3db05e27d4fd63d9deb8d5802a", Utc(2026, 10, 29, 12), "es-AR_terms_2026-10-29-draft-1017.md"),
        (new("a5221be8-6bcd-5fce-8d9a-646e2db6aa7b"), 1, "2026-10-29-draft-1017", "en", "9f66104ef5251fdd5dde134f7e7c019548b9876e8ee2d0e4b666b1091902a190", Utc(2026, 10, 29, 12), "en_terms_2026-10-29-draft-1017.md"),
        (new("d88f4a96-9e5c-52a5-b595-5fbe0aba79c2"), 2, "2026-10-31-draft-2", "es-AR", "73e35f017c10e9a3fccc618c11dc4875625008e864abd59b8c32b10222de7a16", Utc(2026, 10, 31, 15), "es-AR_dpa_2026-10-31-draft-2.md"),
        (new("406834b0-722e-5503-a3dc-662edc4e3a09"), 2, "2026-10-31-draft-2", "en", "a75c081f7031098b6490cbb5f2ec87d4ef52538d3794700ac091253333a13069", Utc(2026, 10, 31, 15), "en_dpa_2026-10-31-draft-2.md"),
        (new("25335414-5434-4ca5-a488-78b9637f7770"), 2, "2026-11-12-draft-3", "es-AR", "a0f3e92a990b5d3d072e3cc93f5f519e26ff1edaa96dd8991152b42c9e1bde72", Utc(2026, 11, 12, 15), "es-AR_dpa_2026-11-12-draft-3.md"),
        (new("df441d39-d8a7-4ef2-9766-285880d78cd9"), 2, "2026-11-12-draft-3", "en", "2a38518d6a050ae58099b75730596d0d0a5718a37bf683b5cec39af95c7fdec6", Utc(2026, 11, 12, 15), "en_dpa_2026-11-12-draft-3.md"),
        (new("9e9fddba-0dca-4966-afdd-7a3850ceb366"), 2, "2026-11-13-draft-4", "es-AR", "9afc2d9200ae1fdb4a119bbd95b7c97c81a30a086392e6acb47856d6a02c2830", Utc(2026, 11, 13, 15), "es-AR_dpa_2026-11-13-draft-4.md"),
        (new("11abfa58-1de7-4f2b-90a9-d5f7707bc88e"), 2, "2026-11-13-draft-4", "en", "7a3c6558972debc6a3d3d622f80b79f2a845705fb937c5320f76c80164209f2f", Utc(2026, 11, 13, 15), "en_dpa_2026-11-13-draft-4.md"),
        (new("cf2aecd2-0073-4985-8b8b-cac98c757f88"), 2, "2026-11-24-draft-5", "es-AR", "e066581b59a981982e77c5fd5b217f1d27d5c310317227335dd7819a1112ec49", Utc(2026, 11, 24, 15), "es-AR_dpa_2026-11-24-draft-5.md"),
        (new("f884776b-ccd5-41eb-997b-341ae51702d9"), 2, "2026-11-24-draft-5", "en", "69852cb3bdede4288b04f2bee57c9b406c0b13ff803d0f5bf1475a7dd72cbb61", Utc(2026, 11, 24, 15), "en_dpa_2026-11-24-draft-5.md"),
        (new("e5b89c87-daef-4b6f-bd0d-137c6581f4f0"), 2, "2026-12-05-draft-6", "es-AR", "bb382944ef2f3bb782415de3f3fdebae81a8bcbc04dd17da1aad0455203e402a", Utc(2026, 12, 5, 12), "es-AR_dpa_2026-12-05-draft-6.md"),
        (new("666ceae8-782d-42c9-a1f1-c92278907a16"), 2, "2026-12-05-draft-6", "en", "d9ebe33dfa4a3948e347318792b36b0a1700e881b40bf9924bbfd2d74584ab2f", Utc(2026, 12, 5, 12), "en_dpa_2026-12-05-draft-6.md"),
        (new("13247d0a-43ba-4bb2-84a3-29a2f829ee8b"), 2, "2026-12-11", "es-AR", "eb7fc6ae4d7c99dd193d490ba48bf19a76ad5a34be05034f6ae1ba636a4f5ba5", Utc(2026, 12, 11, 12), "es-AR_dpa_2026-12-11.md"),
        (new("ba477cd4-9481-4d59-b824-cb08edbaf91a"), 2, "2026-12-11", "en", "844aa60d4c0b866b99b1f44557fab0f439612612979872958ac15e4088c69eff", Utc(2026, 12, 11, 12), "en_dpa_2026-12-11.md"),
        (new("8afa2c92-6a74-49e2-8476-2aa0585459dc"), 1, "2026-11-14-draft-4", "es-AR", "e0bb7a2bfc555e1fec19cedd877273a390e1877cbd8b84de78eb2b02cd05e36a", Utc(2026, 11, 14, 12), "es-AR_terms_2026-11-14-draft-4.md"),
        (new("5512f490-2986-4a45-b867-11fc04b9265a"), 1, "2026-11-14-draft-4", "en", "6519770498c29aa0e98a9e9bb3c52355b5fae67ad8fc3cb06cbea02662d04e48", Utc(2026, 11, 14, 12), "en_terms_2026-11-14-draft-4.md"),
        (new("29802e00-85ff-598f-9dfd-d898b1b9ffce"), 1, "2026-11-02-draft-3", "es-AR", "e2ce121b45e5a61ac54481c65842a212d2f50e1d745a1f235d859fedc62ec903", Utc(2026, 11, 2, 15), "es-AR_terms_2026-11-02-draft-3.md"),
        (new("57a621c0-b1ed-5059-9200-ca4dfb2dd881"), 1, "2026-11-02-draft-3", "en", "e5200f1138d29d4616cda921b2d4196b0b8063f579fa73fc503603a417fb4091", Utc(2026, 11, 2, 15), "en_terms_2026-11-02-draft-3.md"),
        (new("d71080c4-27e7-4495-8f12-dda563e050bc"), 1, "2026-12-05-draft-5", "es-AR", "f1a2ed8d56c1577ade881a1753db9652fa92b704f46a4327dc6e3bd72ac4e23b", Utc(2026, 12, 5, 12), "es-AR_terms_2026-12-05-draft-5.md"),
        (new("f8db34ab-3a18-48a3-a4aa-d25dce7b58d0"), 1, "2026-12-05-draft-5", "en", "10eca168720bb782c7691039e6227368db50438ed898abd79b3fb65a1fb1f260", Utc(2026, 12, 5, 12), "en_terms_2026-12-05-draft-5.md"),
        (new("2516723a-5dd3-4b4f-a09d-2fbfcb584231"), 1, "2026-12-11", "es-AR", "09dc0c8c75b0b82e59ccc4719057551390644f90e5b5de89e38e6af759d12d9c", Utc(2026, 12, 11, 12), "es-AR_terms_2026-12-11.md"),
        (new("353fbb44-bb2d-407e-8c83-491492971687"), 1, "2026-12-11", "en", "999eec87c673729973cedfd5d6b289ca24e29b23c8daf55f3f9a6f0eb8103771", Utc(2026, 12, 11, 12), "en_terms_2026-12-11.md"),
    ];

    private readonly PostgreSqlDatabaseFixture<MerchantAgreementDocumentSeedTests> _fixture;

    public MerchantAgreementDocumentSeedTests(PostgreSqlDatabaseFixture<MerchantAgreementDocumentSeedTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task WholeHistory_OnAFreshDatabase_WritesTheShippedRows()
    {
        var publishedDir = Path.Combine(
            FindRepoRoot(), "src", "api", "ArggonStores.Infrastructure", "Legal", "Published");
        var documents = await ReadDocumentsAsync();
        var shippedVersions = Shipped.Select(row => row.Version).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(Shipped.Length, Shipped.Select(row => row.Id).Distinct().Count());
        Assert.Equal(Shipped.Length, documents.Values.Count(document => shippedVersions.Contains(document.Version)));

        foreach (var (id, documentType, version, locale, sha256, publishedAtUtc, file) in Shipped)
        {
            Assert.True(documents.ContainsKey(id), $"{file} was not written with id {id}.");

            var document = documents[id];
            Assert.Equal(
                (id, documentType, version, locale, sha256, publishedAtUtc),
                (id, document.DocumentType, document.Version, document.Locale, document.Sha256, document.PublishedAtUtc));
            Assert.Equal(sha256, MerchantAgreementDocument.ComputeSha256Hex(document.BodyText));
            Assert.Equal(sha256, MerchantAgreementDocument.ComputeSha256Hex(File.ReadAllBytes(Path.Combine(publishedDir, file))));
        }
    }

    [Theory]
    [InlineData("2000-01-01", null)]
    [InlineData("2026-10-29-draft-1017", MerchantAgreementDocumentType.Dpa)]
    public void Pick_ThatMatchesNoManifestRow_Throws(string version, MerchantAgreementDocumentType? documentType) =>
        Assert.Throws<InvalidOperationException>(() => PublishedManifest.ReadEmbedded(version, documentType));

    private async Task<Dictionary<Guid, (short DocumentType, string Version, string Locale, string Sha256, string BodyText, DateTime PublishedAtUtc)>>
        ReadDocumentsAsync()
    {
        await using var connection = new NpgsqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """SELECT "Id", "DocumentType", "Version", "Locale", "Sha256", "BodyText", "PublishedAtUtc" FROM "MerchantAgreementDocuments";""",
            connection);
        await using var reader = await command.ExecuteReaderAsync();

        var documents = new Dictionary<Guid, (short, string, string, string, string, DateTime)>();
        while (await reader.ReadAsync())
        {
            documents[reader.GetGuid(0)] = (
                reader.GetInt16(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetDateTime(6));
        }

        return documents;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static DateTime Utc(int year, int month, int day, int hour) =>
        new(year, month, day, hour, 0, 0, DateTimeKind.Utc);
}
