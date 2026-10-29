using System.Text;
using ArggonStores.Web.Pages.Public;

namespace ArggonStores.Web.Tests.Legal;

/// <summary>
/// Reviewer on #1020: /dpa must render the published es-AR annex from the same
/// public doc path PublishedLegalSnapshotDriftTests (#1009) pin — no copied text.
/// </summary>
public class PublishedDpaPageDriftTests
{
    private const string EmbeddedName = "ArggonStores.Web.Legal.es-AR.anexo-encargado-tratamiento.md";

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void DpaPage_EmbeddedAnnex_MatchesPublicDoc_ByteForByte()
    {
        var root = FindRepoRoot();
        var publicPath = Path.Combine(root, "docs", "es-AR", "legal", "anexo-encargado-tratamiento.md");
        Assert.True(File.Exists(publicPath), $"missing public doc {publicPath}");

        var publicBytes = File.ReadAllBytes(publicPath);

        var asm = typeof(App).Assembly;
        Assert.Contains(EmbeddedName, asm.GetManifestResourceNames());
        using var stream = asm.GetManifestResourceStream(EmbeddedName);
        Assert.NotNull(stream);
        using var ms = new MemoryStream();
        stream!.CopyTo(ms);
        var embeddedBytes = ms.ToArray();

        Assert.True(
            publicBytes.AsSpan().SequenceEqual(embeddedBytes),
            "Dpa.razor EmbeddedResource differs from docs/es-AR/legal/anexo-encargado-tratamiento.md. " +
            "Keep the csproj Include pointed at that public path — never paste the body into the page.");

        var viaHelper = Dpa.ReadEmbeddedAnnex();
        Assert.False(string.IsNullOrEmpty(viaHelper));
        Assert.Equal(Encoding.UTF8.GetString(publicBytes), viaHelper);
    }
}
