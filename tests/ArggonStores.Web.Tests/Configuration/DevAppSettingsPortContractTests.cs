using System.Text.Json;

namespace ArggonStores.Web.Tests.Configuration;

/// <summary>
/// bug-pos-dev-port-8080-collision-silently-unhealthy: the WASM dev config must not
/// hardcode the POS dev port in <c>Accounts:BaseUrl</c>. The <c>/account/*</c> pages
/// (AccountLogin <c>/account/login</c>, MyProfile <c>/account/profile</c>, MyOrders
/// <c>/account/orders</c>) are routes of this same WASM app, so the dev value is
/// origin-relative (<c>/account</c>) and stays correct when the POS dev port moves
/// (<c>Parameters:pos-http-port</c>). The consumer contract is string concatenation
/// (<c>AccountsBaseUrl.TrimEnd('/') + "/login"</c>), which yields a valid same-origin
/// href for a root-relative base — the storefront links never parse it with
/// <see cref="Uri"/>.
/// </summary>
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

        // The /account/* pages are routes of this app; anything else would silently
        // send the storefront links somewhere unintended.
        Assert.Equal(ExpectedOriginRelativeBaseUrl, baseUrl!.TrimEnd('/'));

        // Consumer contract (StorefrontCartAside / StorefrontCheckout.LoginUrl):
        // TrimEnd('/') + "/login" must stay a root-relative, same-origin href.
        var loginHref = baseUrl.TrimEnd('/') + "/login";
        Assert.Equal("/account/login", loginHref);
        Assert.StartsWith("/", loginHref, StringComparison.Ordinal);
    }

    [Fact]
    public void ApiBaseUrl_StaysAbsolute_DevelopmentOnly()
    {
        var root = DevAppSettings();

        // The API is a separate origin in dev; only the Accounts base is relative.
        // Deliberately does not pin the port: the contract is "absolute http(s) URL
        // HttpClient can resolve relative paths against", not which port it uses.
        var apiBaseUrl = root.GetProperty("ApiBaseUrl").GetString();
        Assert.False(string.IsNullOrWhiteSpace(apiBaseUrl), "ApiBaseUrl must not be empty");
        Assert.True(
            Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var uri),
            $"ApiBaseUrl must stay absolute so HttpClient can resolve relative API paths, got '{apiBaseUrl}'");
        Assert.True(uri!.Scheme is "http" or "https", $"ApiBaseUrl must be http(s), got '{apiBaseUrl}'");
    }
}
