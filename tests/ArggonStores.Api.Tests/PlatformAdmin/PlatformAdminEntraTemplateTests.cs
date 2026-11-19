using System.Text.RegularExpressions;

namespace ArggonStores.Tests.PlatformAdmin;

/// <summary>
/// #1093 H2 / Architect — Entra admin-app template pins F5 step-up optionalClaims
/// (<c>auth_time</c>, <c>amr</c>, <c>acrs</c>) beside <c>groups</c>. Source pins only;
/// no Azure apply.
/// </summary>
public class PlatformAdminEntraTemplateTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static string AdminAppBicep => Path.Combine(
        RepoRoot, "infra", "entra", "platform-admin", "modules", "admin-app.bicep");

    private static string Runbook => Path.Combine(
        RepoRoot, "docs", "runbooks", "platformadmin-entra.md");

    [Fact]
    public void H2_AdminApp_OptionalClaims_IncludeAuthTimeAmrAcrs_OnAccessToken()
    {
        Assert.True(File.Exists(AdminAppBicep), AdminAppBicep);
        var text = File.ReadAllText(AdminAppBicep);

        Assert.Contains("optionalClaims:", text, StringComparison.Ordinal);
        Assert.Contains("accessToken:", text, StringComparison.Ordinal);

        // Claim names must appear as optionalClaims entries (not only in comments).
        Assert.Matches(new Regex(@"name:\s*'groups'", RegexOptions.CultureInvariant), text);
        Assert.Matches(new Regex(@"name:\s*'auth_time'", RegexOptions.CultureInvariant), text);
        Assert.Matches(new Regex(@"name:\s*'amr'", RegexOptions.CultureInvariant), text);
        Assert.Matches(new Regex(@"name:\s*'acrs'", RegexOptions.CultureInvariant), text);

        // Access-token block must include all four (order may vary; count essential pins).
        var accessStart = text.IndexOf("accessToken:", StringComparison.Ordinal);
        var idStart = text.IndexOf("idToken:", StringComparison.Ordinal);
        Assert.True(accessStart >= 0 && idStart > accessStart, "accessToken block before idToken");
        var accessBlock = text[accessStart..idStart];
        foreach (var claim in new[] { "groups", "auth_time", "amr", "acrs" })
        {
            Assert.Contains($"name: '{claim}'", accessBlock, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void H2_AdminApp_OptionalClaims_MirrorOnIdToken()
    {
        var text = File.ReadAllText(AdminAppBicep);
        var idStart = text.IndexOf("idToken:", StringComparison.Ordinal);
        var samlStart = text.IndexOf("saml2Token:", StringComparison.Ordinal);
        Assert.True(idStart >= 0 && samlStart > idStart, "idToken block before saml2Token");
        var idBlock = text[idStart..samlStart];
        foreach (var claim in new[] { "groups", "auth_time", "amr", "acrs" })
        {
            Assert.Contains($"name: '{claim}'", idBlock, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void H2_Runbook_DocumentsAcrsClientRequest_AndNoApply()
    {
        Assert.True(File.Exists(Runbook), Runbook);
        var text = File.ReadAllText(Runbook);

        Assert.Contains("auth_time", text, StringComparison.Ordinal);
        Assert.Contains("amr", text, StringComparison.Ordinal);
        Assert.Contains("acrs", text, StringComparison.Ordinal);
        Assert.Contains("claims challenge", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PlatformAdmin:AuthenticationContext", text, StringComparison.Ordinal);
        Assert.Contains("Do **not** run `az deployment`", text, StringComparison.Ordinal);
        // Approval gate without pinning a personal name (Reviewer low on #1110).
        Assert.Contains("explicit owner approval", text, StringComparison.OrdinalIgnoreCase);
        // Security P3-1/P3-2 — Graph ACR id shape + xms_cc/cp1 client note.
        Assert.Contains("Graph", text, StringComparison.Ordinal);
        Assert.Contains("xms_cc", text, StringComparison.Ordinal);
        Assert.Contains("cp1", text, StringComparison.Ordinal);
    }

    [Fact]
    public void H2_AdminApp_F5OptionalClaims_UseEssentialFalse()
    {
        var text = File.ReadAllText(AdminAppBicep).Replace("\r\n", "\n");
        // groups remains essential:true; F5 claims follow MS samples (essential:false).
        Assert.Matches(
            new Regex(@"name:\s*'groups'\s*\n\s*essential:\s*true", RegexOptions.CultureInvariant),
            text);
        foreach (var claim in new[] { "auth_time", "amr", "acrs" })
        {
            Assert.Matches(
                new Regex($@"name:\s*'{claim}'\s*\n\s*essential:\s*false", RegexOptions.CultureInvariant),
                text);
        }
    }

    [Fact]
    public void H2_AdminApp_StillF13_NoOfflineAccess_AndApplicationGroup()
    {
        var text = File.ReadAllText(AdminAppBicep);
        Assert.Contains("groupMembershipClaims: 'ApplicationGroup'", text, StringComparison.Ordinal);
        Assert.Contains("F13-no-refresh-token", text, StringComparison.Ordinal);
        Assert.Contains("F5-step-up-optional-claims", text, StringComparison.Ordinal);
        // F13: requiredResourceAccess stays empty — do not grant offline_access as a scope.
        Assert.Contains("requiredResourceAccess: []", text, StringComparison.Ordinal);
        Assert.DoesNotContain("value: 'offline_access'", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"offline_access\"", text, StringComparison.OrdinalIgnoreCase);
    }
}
