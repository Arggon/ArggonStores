using System.Text.Json;

namespace ArggonStores.Web.Tests.Configuration;












public class DevAppSettingsPortContractTests
{
    private const string ExpectedOriginRelativeBaseUrl = "/account";

    private static string WebRoot()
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

    private static JsonElement DevAppSettings()
    {
        var path = Path.Combine(WebRoot(), "appsettings.Development.json");
        Assert.True(File.Exists(path), $"appsettings.Development.json not found at {path}");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    [Fact]
    public void AccountsBaseUrl_IsOriginRelative_SoItFollowsThePosDevPort()
    {
        var root = DevAppSettings();
        Assert.True(root.TryGetProperty("Accounts", out var accounts), "Accounts section missing from appsettings.Development.json");
        Assert.True(accounts.TryGetProperty("BaseUrl", out var baseUrlElement), "Accounts:BaseUrl missing from appsettings.Development.json");
        var baseUrl = baseUrlElement.GetString();

        Assert.False(string.IsNullOrWhiteSpace(baseUrl), "Accounts:BaseUrl must not be empty");
        Assert.StartsWith("/", baseUrl, StringComparison.Ordinal);
        Assert.DoesNotContain("http://", baseUrl, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("https://", baseUrl, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("localhost", baseUrl, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(":8080", baseUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void AccountsBaseUrl_StaysTheAccountPagesPath_NotAHost()
    {
        var root = DevAppSettings();
        var baseUrl = root.GetProperty("Accounts").GetProperty("BaseUrl").GetString();



        Assert.Equal(ExpectedOriginRelativeBaseUrl, baseUrl!.TrimEnd('/'));



        var loginHref = baseUrl.TrimEnd('/') + "/login";
        Assert.Equal("/account/login", loginHref);
        Assert.StartsWith("/", loginHref, StringComparison.Ordinal);
    }

    [Fact]
    public void ApiBaseUrl_StaysAbsolute_DevelopmentOnly()
    {
        var root = DevAppSettings();




        var apiBaseUrl = root.GetProperty("ApiBaseUrl").GetString();
        Assert.False(string.IsNullOrWhiteSpace(apiBaseUrl), "ApiBaseUrl must not be empty");
        Assert.True(
            Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var uri),
            $"ApiBaseUrl must stay absolute so HttpClient can resolve relative API paths, got '{apiBaseUrl}'");
        Assert.True(uri!.Scheme is "http" or "https", $"ApiBaseUrl must be http(s), got '{apiBaseUrl}'");
    }
}
