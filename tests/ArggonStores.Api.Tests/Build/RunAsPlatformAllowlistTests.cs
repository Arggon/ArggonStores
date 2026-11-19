using System.Text.RegularExpressions;

namespace ArggonStores.Tests.Build;

/// <summary>
/// Security #1019 / ADR-0008: every <c>RunAsPlatform(</c> call site under <c>src/</c> and
/// <c>scripts/</c> (DbScripts jobs) must be on this allowlist. New call sites need an explicit Security/Architect review.
/// </summary>
public class RunAsPlatformAllowlistTests
{
    // Relative to repo root, forward slashes. Keep sorted.
    private static readonly string[] AllowedRelativePaths =
    [
        "src/api/ArggonStores.Api/Controllers/MercadoPagoWebhookController.cs",
        // #973 PD2 / Security #1019: resolve-only FindStoreIdByMpPreapprovalId under platform;
        // inbox/charge/status writes stay under RunAs(storeId). Accepted on PR #1141.
        "src/api/ArggonStores.Api/Controllers/PlatformMercadoPagoSubscriptionWebhookController.cs",
        "src/api/ArggonStores.Api/HealthChecks/MercadoPagoHealthCheck.cs",
        "src/api/ArggonStores.Api/HealthChecks/PaymentIndexesHealthCheck.cs",
        "src/api/ArggonStores.Api/RateLimiting/RateLimiterPolicyExtensions.cs",
        "src/api/ArggonStores.Api/Services/ConstanciaOverdueService.cs",
        // #1210: platform keyset sweep of RefundPending; per-charge work under RunAs(storeId).
        "src/api/ArggonStores.Api/Services/ArrepentimientoRefundService.cs",
        "src/api/ArggonStores.Api/Services/EmailAcuseReconcileService.cs",
        // #973 Slice 5 / PD5: platform keyset sweep only; per-store work under RunAs(storeId).
        "src/api/ArggonStores.Api/Services/BandEvaluationService.cs",
        "src/api/ArggonStores.Api/Services/MercadoPagoOAuthTokenRefreshService.cs",
        "src/api/ArggonStores.Api/Services/MercadoPagoOrderReconcileService.cs",
        // #974 monotributo tripwire: platform rolling FC−NC sweep; audit writes are platform-scoped.
        "src/api/ArggonStores.Api/Services/MonotributoTripwireService.cs",
        "src/api/ArggonStores.Api/Services/OperationalPurgeService.cs",
        "src/api/ArggonStores.Api/Services/OrderReservationExpiryService.cs",
        // #974 Slice 2b: platform invoice outbox claim only; per-hook issuance under RunAs(storeId).
        "src/api/ArggonStores.Api/Services/PlatformSubscriptionInvoiceService.cs",
        "src/api/ArggonStores.Api/Services/RefreshTokenCleanupService.cs",
        "src/api/ArggonStores.Api/Services/TrialLifecycleGapService.cs",
        "src/api/ArggonStores.Api/Services/WebhookEventProcessingService.cs",
        "src/api/ArggonStores.Application/Auth/CustomerAccountService.cs",
        // #1266 ops resolution: bounded cross-tenant parked-hook read only; the CAS + audit write
        // runs under RunAs(storeId) in the same service.
        "src/api/ArggonStores.Application/Billing/Invoicing/Ops/PlatformInvoiceOpsService.cs",
        // #749 buyer withdrawal (anonymous): lookup by order id before any store scope is
        // known; every repository query/write after it carries the explicit StoreId.
        "src/api/ArggonStores.Application/Orders/WithdrawalService.cs",
        "src/api/ArggonStores.Application/Marketplace/MarketplaceSearchService.cs",
        "src/api/ArggonStores.Application/Orders/OrderService.cs",
        "src/api/ArggonStores.Infrastructure/MercadoPago/MercadoPagoOAuthService.cs",
        // DbScripts: only commands that declare a PlatformReason (read-only
        // check-missing-store-prices); backfill-payment-ids stays unset (raw SQL).
        "scripts/ArggonStores.DbScripts/DbScriptsHost.cs",
    ];

    private static readonly string[] ScannedRoots = ["src", "scripts"];

    private static readonly Regex CallSite = new(
        @"\.RunAsPlatform\s*\(",
        RegexOptions.Compiled);

    // bin/Debug/net10.0 -> tests/ArggonStores.Api.Tests -> tests -> repo root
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
