using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;

public class DesignTokenUsageTest
{
    private static readonly Regex ColorLiteral = new(
        @"#[0-9a-fA-F]{3,8}\b|rgba?\(",
        RegexOptions.Compiled);

    private static readonly Regex CustomPropertyDeclaration = new(
        @"^\s*--[a-z0-9-]+\s*:",
        RegexOptions.Compiled);

    private static string? FindViolation(string path, string text)
    {
        var isStylesheet = path.EndsWith(".css", StringComparison.Ordinal);
        var lineNo = 0;
        foreach (var line in text.Split('\n'))
        {
            lineNo++;
            if (isStylesheet && CustomPropertyDeclaration.IsMatch(line))
            {
                continue;
            }
            var match = ColorLiteral.Match(line);
            if (match.Success)
            {
                return $"{path}:{lineNo} uses {match.Value}; use a @theme token from Styles/app.css instead (add one there if none fits).";
            }
        }
        return null;
    }

    [Fact]
    public void PastDashboardHexViolation_IsDetected()
    {
        var pastMarkup = "<div class=\"px-4 lg:px-6 py-3\" style=\"background-color: #fef3c7;\">";

        var violation = FindViolation("Pages/Dashboard.razor", pastMarkup);

        Assert.NotNull(violation);
        Assert.Contains("#fef3c7", violation, StringComparison.Ordinal);
        Assert.Contains("@theme token", violation, StringComparison.Ordinal);
    }

    [Fact]
    public void FirstPartyStyles_UseThemeTokens()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);
        var web = Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web");
        var separator = Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(web, "*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".razor", StringComparison.Ordinal)
                || path.EndsWith(".css", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{separator}wwwroot{separator}", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{separator}node_modules{separator}", StringComparison.Ordinal))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(files);

        var violations = files
            .Select(path => FindViolation(Path.GetRelativePath(web, path), File.ReadAllText(path)))
            .Where(violation => violation is not null)
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
