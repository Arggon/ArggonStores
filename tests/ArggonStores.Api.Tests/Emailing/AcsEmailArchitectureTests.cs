using System.Xml.Linq;

namespace ArggonStores.Tests.Emailing;

/// <summary>
/// Architect #1176 M2: Application must not reference Azure.Communication.*.
/// ACS SDK types stay inside Infrastructure Emailing.
/// </summary>
public class AcsEmailArchitectureTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void ApplicationProject_DoesNotReference_AzureCommunication()
    {
        var csproj = XDocument.Load(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Application", "ArggonStores.Application.csproj"));
        var pkgs = csproj.Descendants("PackageReference")
            .Select(e => e.Attribute("Include")?.Value ?? "")
            .Where(v => v.Contains("Azure.Communication", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Empty(pkgs);
    }

    [Fact]
    public void ApplicationSources_DoNotMention_AzureCommunication()
    {
        var appDir = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Application");
        var hits = new List<string>();
        foreach (var file in Directory.EnumerateFiles(appDir, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (text.Contains("Azure.Communication", StringComparison.Ordinal)
                || text.Contains("EmailClient", StringComparison.Ordinal))
            {
                hits.Add(Path.GetRelativePath(RepoRoot, file).Replace('\\', '/'));
            }
        }

        Assert.True(hits.Count == 0, "Application referenced ACS types:\n  - " + string.Join("\n  - ", hits));
    }

    [Fact]
    public void Infrastructure_Owns_AcsAdapter()
    {
        var path = Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Infrastructure", "Emailing", "AcsEmailSender.cs");
        Assert.True(File.Exists(path), path);
        var text = File.ReadAllText(path);
        Assert.Contains("IEmailSender", text, StringComparison.Ordinal);
        Assert.DoesNotContain("using Azure.Communication", text, StringComparison.Ordinal);
    }
}
