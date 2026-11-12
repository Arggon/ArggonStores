using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;

/// <summary>
/// PCI DSS 4.0 6.4.3 / 11.6.1 tamper checks for the payment page: CSP allowlist,
/// Mercado Pago SDK URL pin, and script inventory consistency. Complements
/// <see cref="StaticWebAppConfigTests"/> (general CSP shape) and the SWA-served
/// header smoke in azure-pipelines.yml.
/// </summary>
public class PaymentPageScriptIntegrityTests
{
    private const string PinnedMercadoPagoSdkUrl = "https://sdk.mercadopago.com/js/v2";

    /// <summary>
    /// Exact set of <c>src</c> path prefixes authorized in <c>index.html</c>.
    /// Cache-busters (<c>?v=…</c>) are stripped before comparison. Keep in sync
    /// with <c>ArggonManager/docs/security/payment-page-scripts.md</c>.
    /// </summary>
    private static readonly string[] AuthorizedIndexScriptPaths =
    [
        "js/canonical-host.js",
        "js/iconFont.js",
        "_framework/blazor.webassembly.js",
        "js/scrollHeader.js",
        "js/scrollReveal.js",
        "js/mercadopago.js",
        "js/receipt-print.js",
        "js/date-time.js",
        "js/modalDialog.js",
    ];

    private static readonly Regex ScriptSrcRegex = new(
        """<script\b[^>]*\bsrc="([^"]+)"[^>]*>""",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex PinnedUrlAssignmentRegex = new(
        """PINNED_SDK_URL\s*=\s*'([^']+)'""",
        RegexOptions.Compiled);

    private static (DirectoryInfo Root, string WwwRoot) LocatePaths()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var wwwRoot = Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web", "wwwroot");
        Assert.True(Directory.Exists(wwwRoot), $"wwwroot not found at {wwwRoot}");
        return (dir, wwwRoot);
    }

    private static string CspValue(DirectoryInfo root)
    {
        var path = Path.Combine(
            root.FullName,
            "src", "blazor", "ArggonStores.Web", "wwwroot", "staticwebapp.config.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        Assert.True(
            doc.RootElement.TryGetProperty("globalHeaders", out var headers),
            "globalHeaders missing from staticwebapp.config.json");
        Assert.True(
            headers.TryGetProperty("Content-Security-Policy", out var csp),
            "Content-Security-Policy missing from staticwebapp.config.json");
        var value = csp.GetString();
        Assert.False(string.IsNullOrWhiteSpace(value));
        return value!;
    }

    private static string Directive(string csp, string name)
    {
        var match = csp.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .SingleOrDefault(d => d.StartsWith(name + " ", StringComparison.Ordinal)
                || d.Equals(name, StringComparison.Ordinal));
        Assert.False(
            string.IsNullOrEmpty(match),
            $"CSP is missing the '{name}' directive");
        return match!;
    }

    [Fact]
    public void PaymentScriptInventory_ExistsAndListsPinnedSdk()
    {
        var (root, _) = LocatePaths();
        var inventory = Path.Combine(
            root.FullName,
            "ArggonManager", "docs", "security", "payment-page-scripts.md");
        Assert.True(File.Exists(inventory), $"Missing payment script inventory at {inventory}");

        var text = File.ReadAllText(inventory);
        Assert.Contains(PinnedMercadoPagoSdkUrl, text, StringComparison.Ordinal);
        Assert.Contains("SRI not feasible", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("6.4.3", text, StringComparison.Ordinal);
        Assert.Contains("11.6.1", text, StringComparison.Ordinal);
        Assert.Contains("mercadopago.js", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ContentSecurityPolicy_ScriptSrcAllowsOnlySelfWasmMercadoPagoSdkAndBrickCdn()
    {
        var (root, _) = LocatePaths();
        var scriptSrc = Directive(CspValue(root), "script-src");

        Assert.Contains("'self'", scriptSrc);
        Assert.Contains("'wasm-unsafe-eval'", scriptSrc);
        Assert.Contains("https://sdk.mercadopago.com", scriptSrc);
        // MP SDK v2 loads the Card Brick bundle and its chunks from MP's asset
        // CDN (https://http2.mlstatic.com/frontend-assets/op-cho-bricks/...).
        Assert.Contains("https://http2.mlstatic.com", scriptSrc);

        // bug-pos-production-mercado-pago-card-brick-blocked-by-csp: MP injects a
        // per-response inline script (devices/widgets) whose hash changes on every
        // load, so the only ways to run it would be 'unsafe-inline' or a nonce —
        // both unacceptable on a static SPA that holds auth tokens. Keep them out.
        Assert.DoesNotContain("'unsafe-inline'", scriptSrc);
        Assert.DoesNotContain("'unsafe-eval'", scriptSrc);
        Assert.DoesNotContain("'strict-dynamic'", scriptSrc);

        // Tokens after "script-src" — refuse unexpected hosts / unsafe-inline / bare schemes.
        var tokens = scriptSrc.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Skip(1)
            .ToArray();
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "'self'",
            "'wasm-unsafe-eval'",
            "https://sdk.mercadopago.com",
            "https://http2.mlstatic.com",
        };
        foreach (var token in tokens)
        {
            Assert.True(
                allowed.Contains(token),
                $"script-src contains unauthorized token '{token}'. Update payment-page-scripts.md and Security review before expanding.");
        }
    }

    [Fact]
    public void ContentSecurityPolicy_AllowsMercadoPagoIframesBrickAssetsAndApi()
    {
        var (root, _) = LocatePaths();
        var csp = CspValue(root);

        var frameSrc = Directive(csp, "frame-src");
        // Payment / Secure Fields iframes are on *.mercadopago.com; SDK v2 builds
        // its authentication/OTP iframes on the apex, which the wildcard does not match.
        Assert.Contains("https://*.mercadopago.com", frameSrc);
        Assert.Contains("https://mercadopago.com", frameSrc);

        var connectSrc = Directive(csp, "connect-src");
        Assert.Contains("'self'", connectSrc);
        // API custom domain (domain step 2) and, during the transition, the Container App host.
        Assert.Contains("https://api.arggonstores.com", connectSrc);
        Assert.Contains("https://*.azurecontainerapps.io", connectSrc);
        // MP API (api.mercadopago.com) plus the Secure Fields hosts
        // (secure-fields.mercadopago.com, api-static.mercadopago.com).
        Assert.Contains("https://api.mercadopago.com", connectSrc);
        Assert.Contains("https://*.mercadopago.com", connectSrc);
        // Brick manifest/i18n JSON and the SDK's melidata telemetry endpoint.
        Assert.Contains("https://http2.mlstatic.com", connectSrc);
        Assert.Contains("https://api.mercadolibre.com", connectSrc);
        // No bare https: scheme (any origin).
        Assert.DoesNotContain(
            "https:",
            connectSrc.Replace("https://", string.Empty, StringComparison.Ordinal));

        var imgSrc = Directive(csp, "img-src");
        // Payment-method logos rendered by the Card Brick come from MP's CDN.
        Assert.Contains("https://http2.mlstatic.com", imgSrc);
    }

    [Fact]
    public void MercadoPagoInterop_LoadsOnlyPinnedSdkUrlWithoutCrossOrigin()
    {
        var (_, wwwRoot) = LocatePaths();
        var jsPath = Path.Combine(wwwRoot, "js", "mercadopago.js");
        var js = File.ReadAllText(jsPath);

        var pin = PinnedUrlAssignmentRegex.Match(js);
        Assert.True(pin.Success, "mercadopago.js must declare PINNED_SDK_URL");
        Assert.Equal(PinnedMercadoPagoSdkUrl, pin.Groups[1].Value);

        // Loader must not accept a caller-supplied URL parameter.
        Assert.Contains("mp.loadSdk = function ()", js, StringComparison.Ordinal);
        Assert.DoesNotContain("mp.loadSdk = function (url", js, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("isAuthorizedSdkUrl", js, StringComparison.Ordinal);
        Assert.Contains("pinnedSdkUrl", js, StringComparison.Ordinal);
        Assert.Contains("SRI is not feasible", js, StringComparison.Ordinal);

        // The SDK script element's src must be set exactly once, to the pin.
        var srcAssignments = Regex.Matches(js, @"\.src\s*=\s*([^;]+);", RegexOptions.Multiline);
        var assignment = Assert.Single(srcAssignments);
        Assert.Equal("PINNED_SDK_URL", assignment.Groups[1].Value.Trim());

        // No crossorigin without a real SRI hash: alone it only makes the load
        // depend on MP's CORS header.
        Assert.DoesNotMatch(new Regex(@"crossOrigin\s*=|setAttribute\(\s*'crossorigin'", RegexOptions.IgnoreCase), js);
    }

    [Fact]
    public void IndexHtml_ScriptTagsMatchAuthorizedPaymentPageInventory()
    {
        var (_, wwwRoot) = LocatePaths();
        var indexHtml = File.ReadAllText(Path.Combine(wwwRoot, "index.html"));

        var paths = ScriptSrcRegex.Matches(indexHtml)
            .Select(m => m.Groups[1].Value.Split('?', 2)[0].Split('#', 2)[0])
            .ToList();

        Assert.NotEmpty(paths);

        foreach (var path in paths)
        {
            Assert.True(
                AuthorizedIndexScriptPaths.Contains(path, StringComparer.Ordinal),
                $"index.html loads unauthorized script '{path}'. Update payment-page-scripts.md and get Security review.");
            Assert.False(
                path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase),
                $"index.html must not hotlink third-party scripts ('{path}'); MP SDK is loaded only via mercadopago.js pin.");
        }

        foreach (var expected in AuthorizedIndexScriptPaths)
        {
            Assert.Contains(expected, paths);
        }

        Assert.Equal(AuthorizedIndexScriptPaths.Length, paths.Count);
    }
}
