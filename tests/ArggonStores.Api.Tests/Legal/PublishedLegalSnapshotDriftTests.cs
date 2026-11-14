using System.Reflection;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;

namespace ArggonStores.Tests.Legal;

/// <summary>
/// Legal #1009 follow-up / Reviewer M1: embedded click-wrap snapshots under
/// <c>Infrastructure/Legal/Published/</c> must match the publicly rendered
/// Terms/DPA markdown under <c>docs/{locale}/legal/</c>, byte-for-byte, for the
/// <b>current</b> Options versions. Superseded manifest entries (prior Terms drafts)
/// keep their snapshot SHAs pinned against the on-disk Published file so historical
/// digests cannot drift silently (Data N3 / Security P3).
/// Hashes are over the raw UTF-8 LF bytes (no <c>\r\n</c> normalization) so they
/// match the migration seed and
/// <see cref="MerchantAgreementDocument.ComputeSha256Hex(ReadOnlySpan{byte})"/>.
/// A text change without bumping version + snapshot + SHA-256 fails this test.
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

    private static byte[] ReadEmbeddedResourceBytes(string file)
    {
        var asm = typeof(PosDbContext).Assembly;
        var resourceName = asm.GetManifestResourceNames()
            .Single(n => n.EndsWith(file, StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded legal snapshot: {file}");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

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
        var currentCount = 0;
        var supersededCount = 0;
        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString()!;
            var locale = entry.GetProperty("locale").GetString()!;
            var version = entry.GetProperty("version").GetString()!;
            var sha = entry.GetProperty("sha").GetString()!;
            var file = entry.GetProperty("file").GetString()!;
            var superseded = entry.TryGetProperty("superseded", out var s) && s.ValueKind == JsonValueKind.True;

            Assert.Equal(64, sha.Length);

            var embeddedPath = Path.Combine(publishedDir, file);
            Assert.True(File.Exists(embeddedPath), $"missing embedded snapshot {file}");

            // Raw bytes only — no CRLF normalization. Seed/runtime/manifest must agree.
            var diskBytes = File.ReadAllBytes(embeddedPath);
            var resourceBytes = ReadEmbeddedResourceBytes(file);

            Assert.True(
                diskBytes.AsSpan().SequenceEqual(resourceBytes),
                $"On-disk {file} differs from the embedded resource bytes the seed hashes.");

            Assert.DoesNotContain(diskBytes, b => b == (byte)'\r');

            var diskSha = MerchantAgreementDocument.ComputeSha256Hex(diskBytes);
            var resourceSha = MerchantAgreementDocument.ComputeSha256Hex(resourceBytes);
            var stringSha = MerchantAgreementDocument.ComputeSha256Hex(Encoding.UTF8.GetString(diskBytes));

            Assert.Equal(sha, diskSha);
            Assert.Equal(sha, resourceSha);
            Assert.Equal(sha, stringSha);

            if (superseded)
            {
                // Historical draft: pin SHA against Published only; must not be the Options current.
                Assert.NotEqual(ExpectedOptionsVersion(name), version);
                supersededCount++;
            }
            else
            {
                Assert.Equal(ExpectedOptionsVersion(name), version);

                var publicPath = PublicDocPath(root, locale, name);
                Assert.True(File.Exists(publicPath), $"missing public doc {publicPath}");
                var publicBytes = File.ReadAllBytes(publicPath);
                Assert.True(
                    diskBytes.AsSpan().SequenceEqual(publicBytes),
                    $"Embedded snapshot {file} differs from public {publicPath}. " +
                    "Bump MerchantAgreementOptions version, copy the public text into Legal/Published, " +
                    "update published-manifest.json + seed SHAs, then re-seed.");
                Assert.Equal(sha, MerchantAgreementDocument.ComputeSha256Hex(publicBytes));
                currentCount++;
            }

            Assert.True(seen.Add($"{locale}:{name}:{version}"), $"duplicate manifest entry {locale}/{name}/{version}");
        }

        Assert.Equal(4, currentCount);
        Assert.Equal(10, supersededCount);
        Assert.Equal(14, seen.Count);
    }
}
