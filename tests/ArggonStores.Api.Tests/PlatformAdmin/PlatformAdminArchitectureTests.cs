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
        // F13 — Bearer-only admin scheme; no refresh / interactive OIDC (ADR-0010).
        // Step-up placement is covered by S3_* scans below (Architect H1).
        var ext = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Auth", "PlatformAdmin", "PlatformAdminAuthExtensions.cs"));
        Assert.Contains("F13", ext);
        Assert.Contains("no long-lived admin refresh", ext, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("offline_access", ext, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AddOpenIdConnect", ext);
        Assert.DoesNotContain("RefreshToken", ext);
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

    /// <summary>
    /// Architect H1 — RequireRecentStepUp [Authorize] may appear only on the platform-admin
    /// controller surface (<c>PlatformAdminController</c> / <c>api/platform-admin</c>).
    /// Policy registration under Auth/PlatformAdmin is allowed; endpoint attributes elsewhere are not.
    /// </summary>
    [Fact]
    public void S3_RequireRecentStepUp_AuthorizeOnlyOnPlatformAdminController()
    {
        var apiRoot = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api");
        var allowedAuthorizeFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(apiRoot, "Controllers", "PlatformAdminController.cs"),
        };
        // Mentions of the policy name for registration / docs (not endpoint [Authorize]).
        var allowedNonAuthorizeRoots = new[]
        {
            Path.Combine(apiRoot, "Auth", "PlatformAdmin"),
        };

        var authorizeMarkers = new[]
        {
            "Authorize(Policy = PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName)",
            "Authorize(Policy = \"RequireRecentStepUp\")",
            "Policy = \"RequireRecentStepUp\"",
        };

        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(apiRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (allowedAuthorizeFiles.Contains(file))
                continue;
            if (allowedNonAuthorizeRoots.Any(root =>
                    file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    file.StartsWith(root + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                continue;

            var source = File.ReadAllText(file);
            foreach (var marker in authorizeMarkers)
            {
                if (!source.Contains(marker, StringComparison.Ordinal))
                    continue;
                // Policy = "RequireRecentStepUp" without Authorize is still an endpoint attribute shape —
                // only PlatformAdminController may carry it. Auth folder already excluded above.
                violations.Add($"{Path.GetRelativePath(RepoRoot, file)}: {marker}");
            }
        }

        Assert.True(
            violations.Count == 0,
            "RequireRecentStepUp [Authorize] must appear only on PlatformAdminController (Architect H1):\n  - " +
            string.Join("\n  - ", violations));
    }

    /// <summary>
    /// Architect H1 — every admin controller / route carries both PlatformAdmin and RequireRecentStepUp.
    /// Today that is class-level on <c>PlatformAdminController</c> covering all actions under
    /// <c>api/platform-admin</c>; no action may opt out with <c>AllowAnonymous</c>.
    /// </summary>
    [Fact]
    public void S3_EveryAdminRoute_HasPlatformAdminAndRequireRecentStepUp()
    {
        var controllersRoot = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api", "Controllers");
        var adminAuthorizeMarkers = new[]
        {
            "Authorize(Policy = PlatformAdminAuthDefaults.PolicyName)",
            "Authorize(Policy = \"PlatformAdmin\")",
            "Policy = \"PlatformAdmin\"",
        };
        var stepUpAuthorizeMarkers = new[]
        {
            "Authorize(Policy = PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName)",
            "Authorize(Policy = \"RequireRecentStepUp\")",
            "Policy = \"RequireRecentStepUp\"",
        };

        var missingStepUp = new List<string>();
        var missingPlatformAdmin = new List<string>();
        var platformAdminFiles = new List<string>();

        foreach (var file in Directory.EnumerateFiles(controllersRoot, "*.cs", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            var rel = Path.GetRelativePath(RepoRoot, file);
            var hasPlatformAdmin = adminAuthorizeMarkers.Any(m => source.Contains(m, StringComparison.Ordinal));
            var hasStepUp = stepUpAuthorizeMarkers.Any(m => source.Contains(m, StringComparison.Ordinal));
            var isPlatformAdminRoute = source.Contains("api/platform-admin", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith("PlatformAdminController.cs", StringComparison.OrdinalIgnoreCase);

            if (hasPlatformAdmin || isPlatformAdminRoute)
            {
                platformAdminFiles.Add(rel);
                if (!hasPlatformAdmin)
                    missingPlatformAdmin.Add(rel);
                if (!hasStepUp)
                    missingStepUp.Add(rel);
            }
            else if (hasStepUp)
            {
                missingPlatformAdmin.Add(rel + " (RequireRecentStepUp without PlatformAdmin)");
            }
        }

        Assert.True(
            platformAdminFiles.Count > 0,
            "Expected at least one PlatformAdmin controller under Controllers/");

        Assert.True(
            missingPlatformAdmin.Count == 0,
            "Every admin controller must carry [Authorize(PlatformAdmin)] (Architect H1):\n  - " +
            string.Join("\n  - ", missingPlatformAdmin));

        Assert.True(
            missingStepUp.Count == 0,
            "Every admin controller must also carry [Authorize(RequireRecentStepUp)] (Architect H1):\n  - " +
            string.Join("\n  - ", missingStepUp));

        // Class-level both policies + no anonymous escape hatches on the stub surface.
        var controllerPath = Path.Combine(controllersRoot, "PlatformAdminController.cs");
        var controller = File.ReadAllText(controllerPath);
        Assert.Contains("[Route(\"api/platform-admin\")]", controller);
        Assert.Contains("Authorize(Policy = PlatformAdminAuthDefaults.PolicyName)", controller);
        Assert.Contains("Authorize(Policy = PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName)", controller);
        Assert.DoesNotContain("AllowAnonymous", controller);

        // Every Http* action on PlatformAdminController is covered by the class-level pair
        // (no method-level policy stripping). Count actions for a minimal surface pin.
        var httpActions = 0;
        foreach (var line in controller.Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("[Http", StringComparison.Ordinal))
                httpActions++;
        }

        Assert.True(httpActions >= 2, $"Expected ping + step-up-check (and future admin routes) on PlatformAdminController, found {httpActions} Http* attributes.");
    }

    /// <summary>
    /// Architect H1 — S4 source pins: insert-only audit repo, same-txn catalog edit,
    /// no tenant bypass on Application/PlatformAdmin, migration guards + SELECT/INSERT grants.
    /// </summary>
    [Fact]
    public void S4_PlatformAudit_SourcePins_InsertOnlySameTxnNoTenantBypass()
    {
        var auditRepo = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Domain", "Abstractions", "IPlatformAuditRepository.cs"));
        Assert.Contains("AddAsync", auditRepo);
        Assert.DoesNotContain("UpdateAsync", auditRepo);
        Assert.DoesNotContain("DeleteAsync", auditRepo);
        Assert.DoesNotContain("RemoveAsync", auditRepo);

        var service = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Application", "PlatformAdmin", "PlatformCatalogService.cs"));
        Assert.Contains("ExecuteInTransactionAsync", service);
        Assert.Contains("AddAsync", service);
        Assert.Contains("SaveChangesAsync", service);

        var appAdminRoot = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Application", "PlatformAdmin");
        foreach (var file in Directory.EnumerateFiles(appAdminRoot, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("IgnoreQueryFilters", text);
            Assert.DoesNotContain("RunAsPlatform", text);
        }

        var migration = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Infrastructure", "Migrations",
            "20261101165826_AddPlatformAudits1093S4.cs"));
        Assert.Contains("PlatformAudits_guard", migration);
        Assert.Contains("GRANT SELECT, INSERT ON TABLE public.\"PlatformAudits\"", migration);
        Assert.Contains("REVOKE UPDATE, DELETE ON TABLE public.\"PlatformAudits\"", migration);
        Assert.Contains("ActorTid", migration);
    }
}

