using System.Text.RegularExpressions;

namespace ArggonStores.Tests.Billing.Constancia;

public class EmailAcuseReconcileServiceTests
{
    [Fact]
    public void CatchBlock_LogsExceptionTypeAndCodeOnly()
    {
        // Security P3: no exception message / stack in the structured template.
        var root = FindRepoRoot();
        var path = Path.Combine(root, "src", "api", "ArggonStores.Api", "Services", "EmailAcuseReconcileService.cs");
        var src = File.ReadAllText(path);
        Assert.Contains("exceptionType={ExceptionType}", src, StringComparison.Ordinal);
        Assert.Contains("exceptionCode={ExceptionCode}", src, StringComparison.Ordinal);
        Assert.DoesNotContain("{ex.Message}", src, StringComparison.Ordinal);
        Assert.DoesNotContain("ex.ToString()", src, StringComparison.Ordinal);
        Assert.DoesNotContain("{Exception}", src, StringComparison.Ordinal);
        Assert.False(Regex.IsMatch(src, @"LogError\(\s*ex,"), "must not LogError(ex, ...)");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ArggonStores.sln"))
                || File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("repo root not found");
    }
}
