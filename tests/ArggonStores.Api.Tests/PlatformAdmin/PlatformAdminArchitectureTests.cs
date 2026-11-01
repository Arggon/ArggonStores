using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.PlatformAdmin;

/// <summary>
/// A8 — policy is scheme-bound (not a role-string check); no UserRole.PlatformAdmin;
/// app issuer surface does not emit admin claims; no seed/appsettings grant path.
/// </summary>
public class PlatformAdminArchitectureTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void A8_UserRole_Enum_HasNoPlatformAdmin()
    {
        var names = Enum.GetNames<UserRole>();
        Assert.DoesNotContain(names, n => n.Contains("Platform", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, n => n.Equals("Admin", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A8_NoIsInRolePlatformAdmin_InSource()
    {
        var roots = new[]
        {
            Path.Combine(RepoRoot, "src"),
            Path.Combine(RepoRoot, "tests"),
        };
        var forbidden = new[]
        {
            "IsInRole(\"PlatformAdmin\")",
            "IsInRole(\"platformadmin\")",
            "IsInRole(\"Platform Admin\")",
            "Roles = \"PlatformAdmin\"",
            "Roles = \"PlatformAdmin,",
            "UserRole.PlatformAdmin",
        };
        var violations = new List<string>();
        foreach (var root in roots)
        {
            foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                // Allow this architecture test file to mention the forbidden strings.
                if (file.EndsWith("PlatformAdminArchitectureTests.cs", StringComparison.Ordinal))
                    continue;
                var text = File.ReadAllText(file);
                foreach (var token in forbidden)
                {
                    if (text.Contains(token, StringComparison.Ordinal))
                        violations.Add($"{Path.GetRelativePath(RepoRoot, file)}: {token}");
                }
            }
        }

        Assert.True(violations.Count == 0,
            "PlatformAdmin must not be a role-string / UserRole check (F18/A8):\n  - " +
            string.Join("\n  - ", violations));
    }

    [Fact]
    public void A8_PolicyIsSchemeBound_NotRoleString()
    {
        var ext = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Auth", "PlatformAdmin", "PlatformAdminAuthExtensions.cs"));
        Assert.Contains("AddAuthenticationSchemes(PlatformAdminAuthDefaults.AuthenticationScheme)", ext);
        Assert.Contains("PlatformAdminRequirement", ext);
        Assert.DoesNotContain("RequireRole", ext);

        var handler = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Auth", "PlatformAdmin", "PlatformAdminRequirement.cs"));
        Assert.Contains("AuthenticationType", handler);
        Assert.Contains("GroupsClaimType", handler);
        Assert.DoesNotContain("IsInRole", handler);
    }

    [Fact]
    public void A8_JwtTokenGenerator_DoesNotEmitAdminGroupClaim()
    {
        var path = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Infrastructure", "Auth", "JwtTokenGenerator.cs");
        var text = File.ReadAllText(path);
        Assert.DoesNotContain("groups", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PlatformAdmin", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(PlatformAdminAuthDefaults.PolicyName + "Claim", text);
    }

    [Fact]
    public void A8_Appsettings_DoesNotGrantAdminByDefault()
    {
        var appsettings = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "appsettings.json"));
        // Kill switch off in committed defaults (F19 fail-closed). No grant path.
        Assert.Contains("\"Enabled\": false", appsettings, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"AdminUserIds\"", appsettings, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"GrantPlatformAdmin\"", appsettings, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void F14_BearerOnly_Declared_NoCookieSchemeForAdmin()
    {
        var ext = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Auth", "PlatformAdmin", "PlatformAdminAuthExtensions.cs"));
        Assert.Contains("Bearer-only", ext);
        Assert.DoesNotContain("AddCookie", ext);
        Assert.DoesNotContain("AddOpenIdConnect", ext);
    }

    [Fact]
    public void F13_NoAdminRefreshOrOidcInteractiveSession()
    {
        var ext = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Auth", "PlatformAdmin", "PlatformAdminAuthExtensions.cs"));
        Assert.Contains("F13", ext);
        Assert.Contains("no long-lived admin refresh", ext, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("offline_access", ext, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AddOpenIdConnect", ext);
        Assert.DoesNotContain("RefreshToken", ext);

        var controller = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Controllers", "PlatformAdminController.cs"));
        Assert.Contains("RequireRecentStepUpPolicyName", controller);
    }

    [Fact]
    public void S3_RequireRecentStepUp_PolicyIsRegisteredAndSchemeBound()
    {
        var ext = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Auth", "PlatformAdmin", "PlatformAdminAuthExtensions.cs"));
        Assert.Contains("RequireRecentStepUpPolicyName", ext);
        Assert.Contains("RequireRecentStepUpRequirement", ext);
        Assert.Contains("RequireRecentStepUpAuthorizationHandler", ext);

        var handler = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Auth", "PlatformAdmin", "RequireRecentStepUpRequirement.cs"));
        Assert.Contains("AuthTimeClaimType", handler);
        Assert.Contains("AmrClaimType", handler);
        Assert.Contains("AcrsClaimType", handler);
        Assert.Contains("MaxStepUpAge", handler);
        Assert.DoesNotContain("IsInRole", handler);
    }

    [Fact]
    public void S3_EveryPlatformAdminAuthorize_AlsoRequiresRecentStepUp()
    {
        var controllersRoot = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api");
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(controllersRoot, "*.cs", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            var hasPlatformAdmin =
                source.Contains("Authorize(Policy = PlatformAdminAuthDefaults.PolicyName)", StringComparison.Ordinal) ||
                source.Contains("Policy = \"PlatformAdmin\"", StringComparison.Ordinal);
            if (!hasPlatformAdmin)
                continue;

            var hasStepUp =
                source.Contains("Authorize(Policy = PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName)", StringComparison.Ordinal) ||
                source.Contains("Policy = \"RequireRecentStepUp\"", StringComparison.Ordinal);
            if (!hasStepUp)
                violations.Add(Path.GetRelativePath(RepoRoot, file));
        }

        Assert.True(
            violations.Count == 0,
            "Every PlatformAdmin [Authorize] must also carry RequireRecentStepUp (S3; document exceptions if any):\n  - " +
            string.Join("\n  - ", violations));
    }
}
