using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Tests.Legal;

/// <summary>
/// Legal #1009 follow-up: embedded click-wrap snapshots under
/// <c>Infrastructure/Legal/Published/</c> must match the publicly rendered
/// Terms/DPA markdown under <c>docs/{locale}/legal/</c>. A text change without
/// bumping version + snapshot + SHA-256 fails this test.
/// </summary>
public class PublishedLegalSnapshotDriftTests
{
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

    private static string Sha256HexUtf8(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private static string PublicDocPath(string repoRoot, string locale, string name) =>
        (locale, name) switch
        {
            ("es-AR", "Terms") => Path.Combine(repoRoot, "docs", "es-AR", "legal", "acuerdo-con-el-comercio.md"),
            ("es-AR", "Dpa") => Path.Combine(repoRoot, "docs", "es-AR", "legal", "anexo-encargado-tratamiento.md"),
            ("en", "Terms") => Path.Combine(repoRoot, "docs", "en", "legal", "merchant-agreement.md"),
            ("en", "Dpa") => Path.Combine(repoRoot, "docs", "en", "legal", "data-processing-annex.md"),
            _ => throw new ArgumentOutOfRangeException(nameof(name), $"{locale}/{name}"),
        };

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
            root, "src", "api", "ArggonStores.Infrastructure", "Legal", "published-manifest.json");
        var publishedDir = Path.Combine(
            root, "src", "api", "ArggonStores.Infrastructure", "Legal", "Published");

        Assert.True(File.Exists(manifestPath), $"missing manifest at {manifestPath}");
        Assert.True(Directory.Exists(publishedDir), $"missing Published dir at {publishedDir}");

        using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString()!;
            var locale = entry.GetProperty("locale").GetString()!;
            var version = entry.GetProperty("version").GetString()!;
            var sha = entry.GetProperty("sha").GetString()!;
            var file = entry.GetProperty("file").GetString()!;

            Assert.Equal(64, sha.Length);
            Assert.Equal(ExpectedOptionsVersion(name), version);

            var embeddedPath = Path.Combine(publishedDir, file);
            Assert.True(File.Exists(embeddedPath), $"missing embedded snapshot {file}");

            var publicPath = PublicDocPath(root, locale, name);
            Assert.True(File.Exists(publicPath), $"missing public doc {publicPath}");

            // Normalize to LF so Windows checkouts don't false-fail on CRLF.
            var embedded = File.ReadAllText(embeddedPath).Replace("\r\n", "\n");
            var publicText = File.ReadAllText(publicPath).Replace("\r\n", "\n");

            var embeddedSha = Sha256HexUtf8(embedded);
            var publicSha = Sha256HexUtf8(publicText);
            var domainSha = MerchantAgreementDocument.ComputeSha256Hex(embedded);

            Assert.True(
                string.Equals(embedded, publicText, StringComparison.Ordinal),
                $"Embedded snapshot {file} differs from public {publicPath}. " +
                "Bump MerchantAgreementOptions version, copy the public text into Legal/Published, " +
                "update published-manifest.json + seed SHAs, then re-seed.");

            Assert.Equal(sha, embeddedSha);
            Assert.Equal(sha, publicSha);
            Assert.Equal(sha, domainSha);

            Assert.True(seen.Add($"{locale}:{name}:{version}"), $"duplicate manifest entry {locale}/{name}/{version}");
        }

        Assert.Equal(4, seen.Count);
    }
}
