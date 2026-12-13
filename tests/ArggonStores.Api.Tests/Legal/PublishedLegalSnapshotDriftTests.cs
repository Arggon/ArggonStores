using System.Text;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Legal;

namespace ArggonStores.Tests.Legal;

public class PublishedLegalSnapshotDriftTests
{
    private static readonly (string Locale, string Name, string File)[] PublicDocuments =
    [
        ("es-AR", "Terms", Path.Combine("docs", "es-AR", "legal", "acuerdo-con-el-comercio.md")),
        ("es-AR", "Dpa", Path.Combine("docs", "es-AR", "legal", "anexo-encargado-tratamiento.md")),
        ("en", "Terms", Path.Combine("docs", "en", "legal", "merchant-agreement.md")),
        ("en", "Dpa", Path.Combine("docs", "en", "legal", "data-processing-annex.md")),
    ];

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

    private static string PublicDocPath(string repoRoot, string locale, string name) =>
        Path.Combine(repoRoot, PublicDocuments.Single(document => document.Locale == locale && document.Name == name).File);

    private static string ExpectedOptionsVersion(string name) =>
        name switch
        {
            "Terms" => MerchantAgreementOptions.DefaultTermsVersion,
            "Dpa" => MerchantAgreementOptions.DefaultDpaVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };

    [Fact]
    public void EmbeddedSnapshots_MatchPublicDocs_AndManifestSha_UnlessVersionBumped()
    {
        var root = FindRepoRoot();
        var manifestPath = Path.Combine(
            root, "src", "api", "ArggonStores.Infrastructure", "Legal", PublishedManifest.FileName);
        var publishedDir = Path.Combine(
            root, "src", "api", "ArggonStores.Infrastructure", "Legal", "Published");

        Assert.True(File.Exists(manifestPath), $"missing manifest at {manifestPath}");
        Assert.True(Directory.Exists(publishedDir), $"missing Published dir at {publishedDir}");

        var rows = PublishedManifest.ReadEmbedded();
        Assert.True(
            rows.SequenceEqual(PublishedManifest.Read(File.ReadAllBytes(manifestPath))),
            "On-disk published-manifest.json differs from the embedded copy the seed reads.");

        var current = rows.Where(row => !row.Superseded).Select(row => (row.Locale, row.Name)).Order();
        Assert.Equal(
            PublicDocuments.Select(document => (document.Locale, document.Name)).Order().ToList(),
            current.ToList());

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            Assert.Equal(64, row.Sha256.Length);

            var diskBytes = File.ReadAllBytes(Path.Combine(publishedDir, row.File));
            var resourceBytes = PublishedManifest.ReadEmbeddedFile(row.File);

            Assert.True(
                diskBytes.AsSpan().SequenceEqual(resourceBytes),
                $"On-disk {row.File} differs from the embedded resource bytes the seed hashes.");

            Assert.DoesNotContain(diskBytes, b => b == (byte)'\r');

            var diskSha = MerchantAgreementDocument.ComputeSha256Hex(diskBytes);
            var resourceSha = MerchantAgreementDocument.ComputeSha256Hex(resourceBytes);
            var stringSha = MerchantAgreementDocument.ComputeSha256Hex(Encoding.UTF8.GetString(diskBytes));

            Assert.Equal(row.Sha256, diskSha);
            Assert.Equal(row.Sha256, resourceSha);
            Assert.Equal(row.Sha256, stringSha);

            if (row.Superseded)
            {
                Assert.NotEqual(ExpectedOptionsVersion(row.Name), row.Version);
            }
            else
            {
                Assert.Equal(ExpectedOptionsVersion(row.Name), row.Version);

                var publicPath = PublicDocPath(root, row.Locale, row.Name);
                Assert.True(File.Exists(publicPath), $"missing public doc {publicPath}");
                var publicBytes = File.ReadAllBytes(publicPath);
                Assert.True(
                    diskBytes.AsSpan().SequenceEqual(publicBytes),
                    $"Embedded snapshot {row.File} differs from public {publicPath}. " +
                    "Bump MerchantAgreementOptions version, copy the public text into Legal/Published, " +
                    "update published-manifest.json + seed SHAs, then re-seed.");
                Assert.Equal(row.Sha256, MerchantAgreementDocument.ComputeSha256Hex(publicBytes));
            }

            Assert.True(seen.Add($"{row.Locale}:{row.Name}:{row.Version}"), $"duplicate manifest entry {row.Locale}/{row.Name}/{row.Version}");
        }

        var catalogued = rows.Select(row => row.File).ToHashSet(StringComparer.Ordinal);
        var orphan = Directory.EnumerateFiles(publishedDir)
            .Select(Path.GetFileName)
            .FirstOrDefault(file => !catalogued.Contains(file!));
        Assert.True(orphan is null, $"{orphan} sits under Legal/Published with no row in published-manifest.json.");
    }
}
