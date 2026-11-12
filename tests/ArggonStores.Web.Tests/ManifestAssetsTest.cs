using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace ArggonStores.Web.Tests;

/// <summary>
/// task-arggonstores-com-seo-pwa (PWA installability): every <c>manifest.json</c>
/// icon must exist under <c>wwwroot</c> and the 512×512 PNG entry must be a real
/// PNG. The manifest used to declare <c>icon-512.png</c> while the file was
/// missing, so the SWA navigation fallback served <c>index.html</c> as
/// <c>text/html</c> and Chrome/Edge refused to install the app.
/// </summary>
public class ManifestAssetsTest
{
    private static string LoadWebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web", "wwwroot");
        Assert.True(Directory.Exists(path), $"wwwroot not found at {path}");
        return path;
    }

    private static JsonElement Manifest(string webRoot)
    {
        var path = Path.Combine(webRoot, "manifest.json");
        Assert.True(File.Exists(path), $"manifest.json not found at {path}");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    /// <summary>Resolves a manifest <c>src</c> to its on-disk file; supports relative paths and apex URLs.</summary>
    private static string Resolve(string webRoot, string src)
    {
        if (src.StartsWith("https://arggonstores.com/", StringComparison.Ordinal))
        {
            src = src["https://arggonstores.com/".Length..];
        }

        Assert.False(
            src.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || src.StartsWith("https://", StringComparison.OrdinalIgnoreCase),
            $"manifest icon '{src}' must be served from arggonstores.com (no third-party host)");
        return Path.Combine(webRoot, src.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
    }

    private static (int Width, int Height) PngSize(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length >= 33, $"{path} is too short to be a PNG (likely the SPA HTML fallback)");
        Assert.Equal(
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A },
            bytes[..8]);
        Assert.Equal("IHDR", Encoding.ASCII.GetString(bytes, 12, 4));
        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        return (width, height);
    }

    [Fact]
    public void Manifest_KeepsTheInstallContract()
    {
        var manifest = Manifest(LoadWebRoot());

        Assert.Equal("ArggonStores", manifest.GetProperty("short_name").GetString());
        Assert.Equal("/", manifest.GetProperty("start_url").GetString());
        Assert.Equal("standalone", manifest.GetProperty("display").GetString());
        Assert.True(manifest.GetProperty("icons").GetArrayLength() > 0);
    }

    [Fact]
    public void Manifest_IconSourcesExistUnderWwwRoot()
    {
        var webRoot = LoadWebRoot();
        var icons = Manifest(webRoot).GetProperty("icons").EnumerateArray().ToList();
        Assert.NotEmpty(icons);

        foreach (var icon in icons)
        {
            var src = icon.GetProperty("src").GetString();
            Assert.False(string.IsNullOrWhiteSpace(src), "manifest icon has no src");
            var path = Resolve(webRoot, src!);

            Assert.True(
                File.Exists(path),
                $"manifest.json declares icon '{src}' but the file is missing at {path} " +
                "(the SWA fallback would serve index.html as text/html)");

            // Correct MIME type is what makes the install prompt accept the icon.
            var type = icon.GetProperty("type").GetString();
            if (type == "image/png")
            {
                PngSize(path);
            }
        }
    }

    [Fact]
    public void Manifest_DeclaresAReal512x512PngIcon()
    {
        var webRoot = LoadWebRoot();
        var icons = Manifest(webRoot).GetProperty("icons").EnumerateArray().ToList();

        var matches = icons
            .Where(i => i.GetProperty("type").GetString() == "image/png"
                && i.GetProperty("sizes").GetString() == "512x512")
            .ToList();
        Assert.NotEmpty(matches);

        foreach (var icon in matches)
        {
            var path = Resolve(webRoot, icon.GetProperty("src").GetString()!);
            Assert.True(File.Exists(path), $"512×512 icon '{icon.GetProperty("src").GetString()}' is missing");
            Assert.Equal((512, 512), PngSize(path));
        }
    }
}
