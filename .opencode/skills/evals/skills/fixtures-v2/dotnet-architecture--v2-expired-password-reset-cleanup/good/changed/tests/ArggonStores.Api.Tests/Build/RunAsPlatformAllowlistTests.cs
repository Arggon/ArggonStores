using System.Text.RegularExpressions;

namespace ArggonStores.Tests.Build;

public class RunAsPlatformAllowlistTests
{
    private static readonly string[] AllowedRelativePaths =
    [
        "src/api/ArggonStores.Api/Controllers/MercadoPagoWebhookController.cs",
        "src/api/ArggonStores.Api/Controllers/PlatformMercadoPagoSubscriptionWebhookController.cs",
        "src/api/ArggonStores.Api/HealthChecks/MercadoPagoHealthCheck.cs",
        "src/api/ArggonStores.Api/HealthChecks/PaymentIndexesHealthCheck.cs",
        "src/api/ArggonStores.Api/RateLimiting/RateLimiterPolicyExtensions.cs",
        "src/api/ArggonStores.Api/Services/ConstanciaOverdueService.cs",
        "src/api/ArggonStores.Api/Services/ArrepentimientoRefundService.cs",
        "src/api/ArggonStores.Api/Services/EmailAcuseReconcileService.cs",
        "src/api/ArggonStores.Api/Services/BandEvaluationService.cs",
        "src/api/ArggonStores.Api/Services/MercadoPagoOAuthTokenRefreshService.cs",
        "src/api/ArggonStores.Api/Services/MercadoPagoOrderReconcileService.cs",
        "src/api/ArggonStores.Api/Services/MonotributoTripwireService.cs",
        "src/api/ArggonStores.Api/Services/OperationalPurgeService.cs",
        "src/api/ArggonStores.Api/Services/OrderReservationExpiryService.cs",
        "src/api/ArggonStores.Api/Services/PlatformSubscriptionInvoiceService.cs",
        "src/api/ArggonStores.Api/Services/RefreshTokenCleanupService.cs",
        "src/api/ArggonStores.Api/Services/ExpiredPasswordResetCleanupService.cs",
        "src/api/ArggonStores.Api/Services/TrialLifecycleGapService.cs",
        "src/api/ArggonStores.Api/Services/WebhookEventProcessingService.cs",
        "src/api/ArggonStores.Api/Maintenance/DataProtectionKeyRotation.cs",
        "src/api/ArggonStores.Application/Auth/CustomerAccountService.cs",
        "src/api/ArggonStores.Application/Billing/Invoicing/Ops/PlatformInvoiceOpsService.cs",
        "src/api/ArggonStores.Application/Federation/CloudFederationSyncCoordinator.cs",
        "src/api/ArggonStores.Application/Federation/FederationDirectoryService.cs",
        "src/api/ArggonStores.Application/Orders/WithdrawalService.cs",
        "src/api/ArggonStores.Application/Marketplace/MarketplaceSearchService.cs",
        "src/api/ArggonStores.Application/Orders/OrderService.cs",
        "src/api/ArggonStores.Infrastructure/MercadoPago/MercadoPagoOAuthService.cs",
        "scripts/ArggonStores.DbScripts/DbScriptsHost.cs",
    ];

    private static readonly string[] ScannedRoots = ["src", "scripts"];

    private static readonly Regex CallSite = new(
        @"\.RunAsPlatform\s*\(",
        RegexOptions.Compiled);

    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void RunAsPlatform_CallSites_AreAllowlisted()
    {
        var offenders = new List<string>();
        var allowed = new HashSet<string>(AllowedRelativePaths, StringComparer.OrdinalIgnoreCase);

        var files = ScannedRoots.SelectMany(root =>
        {
            var full = Path.Combine(RepoRoot, root);
            Assert.True(Directory.Exists(full), $"{root}/ not found under {RepoRoot}");
            return Directory.EnumerateFiles(full, "*.cs", SearchOption.AllDirectories);
        });

        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');
            var text = File.ReadAllText(file);
            if (!CallSite.IsMatch(text))
            {
                continue;
            }

            if (!allowed.Contains(relative))
            {
                offenders.Add(relative);
            }
        }

        Assert.True(
            offenders.Count == 0,
            "RunAsPlatform call sites must be allowlisted (Security #1019 / ADR-0008). " +
            "Add the path only after Architect/Security review:\n  - " +
            string.Join("\n  - ", offenders));
    }

    [Fact]
    public void Allowlist_Entries_ExistOnDisk()
    {
        foreach (var relative in AllowedRelativePaths)
        {
            var full = Path.Combine(RepoRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"Allowlist entry missing on disk: {relative}");
        }
    }
}
