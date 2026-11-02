
namespace ArggonStores.Api.Tests.Security;

/// <summary>
/// #982 — ACA ingress does not emit HSTS; Production-like hosts must call UseHsts
/// after forwarded headers with a conservative max-age (no preload).
/// </summary>
public class HstsConfigurationTests
{
    private static string ReadProgramCs()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "api", "ArggonStores.Api", "Program.cs");
        Assert.True(File.Exists(path), path);
        return File.ReadAllText(path);
    }

    [Fact]
    public void Program_RegistersHstsForProductionLikeHosts()
    {
        var src = ReadProgramCs();
        Assert.Contains("AddHsts", src, StringComparison.Ordinal);
        Assert.Contains("UseHsts()", src, StringComparison.Ordinal);
        Assert.Contains("IsProductionLike()", src, StringComparison.Ordinal);
        Assert.Contains("31_536_000", src, StringComparison.Ordinal);
        Assert.Contains("IncludeSubDomains = true", src, StringComparison.Ordinal);
        Assert.Contains("Preload = false", src, StringComparison.Ordinal);
        // UseHsts must follow forwarded headers so Request.IsHttps sees X-Forwarded-Proto.
        var fwd = src.IndexOf("UseAppForwardedHeaders()", StringComparison.Ordinal);
        var hsts = src.IndexOf("UseHsts()", StringComparison.Ordinal);
        Assert.True(fwd >= 0 && hsts > fwd, "UseHsts must be registered after UseAppForwardedHeaders");
    }
}
