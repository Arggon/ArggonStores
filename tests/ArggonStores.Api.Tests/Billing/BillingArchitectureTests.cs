using System.Xml.Linq;

namespace ArggonStores.Tests.Billing;

/// <summary>
/// T-arch-1: Application.Billing must not reference shopper MP ports or Payments.
/// </summary>
public class BillingArchitectureTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void ApplicationBilling_HasNoReferenceToMercadoPagoGatewayOrStoreResolverOrPayments()
    {
        var billingDir = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Application", "Billing");
        Assert.True(Directory.Exists(billingDir), $"Missing {billingDir}");

        var forbidden = new[]
        {
            "IMercadoPagoGateway",
            "IStoreMercadoPagoResolver",
            "ArggonStores.Application.Payments",
            "IFiscalInvoicingGateway",
            "WSAA",
            "WSFE",
        };

        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(billingDir, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (var token in forbidden)
            {
                if (text.Contains(token, StringComparison.Ordinal))
                    violations.Add($"{Path.GetFileName(file)}: {token}");
            }
        }

        Assert.True(violations.Count == 0,
            "Application.Billing references forbidden payments/fiscal ports:\n  - " +
            string.Join("\n  - ", violations));
    }

    [Fact]
    public void ApplicationProject_StillDoesNotReferenceInfrastructure()
    {
        var projectFile = XDocument.Load(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Application", "ArggonStores.Application.csproj"));
        var refs = projectFile.Descendants("ProjectReference")
            .Select(e => e.Attribute("Include")?.Value ?? "")
            .Where(v => v.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase)
                        || v.Contains("ArggonStores.Api", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Empty(refs);
    }

    [Fact]
    public void T_arch_2_StaffControllersResolveAllowKinds_OrHaveDefaults()
    {
        var controllersDir = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api", "Controllers");
        var gateFilter = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api", "Filters", "StoreAccessGateFilter.cs");
        Assert.True(File.Exists(gateFilter));
        var gateText = File.ReadAllText(gateFilter);
        // Default map must list every staff RequireStore controller name.
        foreach (var name in new[]
                 {
                     "Products", "Categories", "Customers", "Dashboard", "Sales", "Cash",
                     "Reports", "Stores", "Storefront", "WebhookEventsAdmin", "Billing"
                 })
        {
            Assert.True(gateText.Contains($"\"{name}\"", StringComparison.Ordinal),
                $"StoreAccessGateFilter default map missing controller {name}");
        }

        Assert.True(Directory.Exists(controllersDir));
        Assert.Contains("StoreAccessAllow", File.ReadAllText(Path.Combine(controllersDir, "ReportsController.cs")));
        Assert.Contains("StoreAccessAllow", File.ReadAllText(Path.Combine(controllersDir, "BillingController.cs")));
        Assert.Contains("StoreAccessAllow", File.ReadAllText(Path.Combine(controllersDir, "MerchantDataExportController.cs")));

        // Public / marketplace must stay outside the gate for staff JWTs (M1/M2).
        Assert.Contains("AllowAnonymous", File.ReadAllText(Path.Combine(controllersDir, "PublicController.cs")));
        var marketplace = File.ReadAllText(Path.Combine(controllersDir, "MarketplaceController.cs"));
        Assert.Contains("GetProductStores", marketplace);
        Assert.Contains("[AllowAnonymous]", marketplace);

        // Support requeue must not default to CatalogMutate (M3).
        Assert.Contains("\"WebhookEventsAdmin\" => [StoreAccessAllowKind.Support]", gateText);

        // OrdersHub connect-time gate hook (Architect nit 4).
        var hub = File.ReadAllText(Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api", "Hubs", "OrdersHub.cs"));
        Assert.Contains("CanBrowseStorefront", hub);
        Assert.Contains("Context.Abort", hub);

        // Publisher re-checks caps on send (Security P2).
        var publisher = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "api", "ArggonStores.Api", "Hubs", "SignalROrderChangedPublisher.cs"));
        Assert.Contains("StoreMayReceiveOpsEventsAsync", publisher);

        // No staff-scoped Minimal API endpoints without allow-kind metadata (Architect nit 4).
        var program = File.ReadAllText(Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api", "Program.cs"));
        Assert.DoesNotContain("MapPost(\"/api/", program);
    }

    [Fact]
    public void InfrastructureBilling_HasNoReferenceToShopperMpPorts()
    {
        var billingDir = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Infrastructure", "Billing");
        Assert.True(Directory.Exists(billingDir), $"Missing {billingDir}");

        var forbidden = new[]
        {
            "IMercadoPagoGateway",
            "IStoreMercadoPagoResolver",
            "ArggonStores.Application.Payments",
            "IFiscalInvoicingGateway",
        };

        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(billingDir, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (var token in forbidden)
            {
                if (text.Contains(token, StringComparison.Ordinal))
                    violations.Add($"{Path.GetFileName(file)}: {token}");
            }
        }

        Assert.True(violations.Count == 0,
            "Infrastructure.Billing references forbidden shopper/fiscal ports:\n  - " +
            string.Join("\n  - ", violations));
    }

    [Fact]
    public void T_mp_4_ApplicationBilling_DefinesPlatformMercadoPagoPort()
    {
        var port = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Application", "Billing", "IPlatformMercadoPagoClient.cs");
        Assert.True(File.Exists(port));
        var text = File.ReadAllText(port);
        Assert.Contains("CreatePreapprovalAsync", text, StringComparison.Ordinal);
        Assert.Contains("UpdatePreapprovalAmountAsync", text, StringComparison.Ordinal);
        Assert.Contains("CancelPreapprovalAsync", text, StringComparison.Ordinal);
        Assert.Contains("GetPreapprovalAsync", text, StringComparison.Ordinal);
        Assert.Contains("GetAuthorizedPaymentAsync", text, StringComparison.Ordinal);
        Assert.Contains("RefundPaymentAsync", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AccessToken", text, StringComparison.Ordinal); // no token params on port
    }

    [Fact]
    public void SaleStoreVolumeSnapshotSource_FiltersByStoreId_AndSumsCompletedInSql()
    {
        var path = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Infrastructure", "Billing", "SaleStoreVolumeSnapshotSource.cs");
        Assert.True(File.Exists(path), path);
        var text = File.ReadAllText(path);
        Assert.Contains("s.StoreId == storeId", text, StringComparison.Ordinal);
        Assert.Contains("SumAsync", text, StringComparison.Ordinal);
        Assert.Contains("SaleStatus.Completed", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ToListAsync", text, StringComparison.Ordinal);
    }

    [Fact]
    public void BandEvaluationProcessor_BindCheckAndIdempotencyBeforeAmountPut()
    {
        var path = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Application", "Billing", "BandEvaluationProcessor.cs");
        Assert.True(File.Exists(path), path);
        var text = File.ReadAllText(path);
        Assert.Contains("TryValidatePreapprovalBind", text, StringComparison.Ordinal);
        Assert.Contains("AmountPutIdempotencyKey", text, StringComparison.Ordinal);
        Assert.Contains("MpAmountReconcileExhausted", text, StringComparison.Ordinal);
        Assert.Contains("internal void SetTestVolumeOverrideArs", text, StringComparison.Ordinal);
        Assert.Contains("permanent_4xx", text, StringComparison.Ordinal);
        Assert.Contains("upstream_exhausted", text, StringComparison.Ordinal);
        Assert.Contains("cause={cause}", text, StringComparison.Ordinal);
        Assert.Contains("priorSuggestedPlanId", text, StringComparison.Ordinal);
        Assert.DoesNotContain("40_000_000m", text, StringComparison.Ordinal);

        var iface = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Application", "Billing", "IBandEvaluationProcessor.cs");
        var ifaceText = File.ReadAllText(iface);
        Assert.DoesNotContain("volumeOverride", ifaceText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SetTestVolumeOverride", ifaceText, StringComparison.Ordinal);
    }

    [Fact]
    public void IReceptorConditionSource_LivesInApplication_AndBillingDoesNotReferenceWsfeAdapters()
    {
        var source = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Application", "Billing", "Receptor", "ReceptorConditionSource.cs");
        Assert.True(File.Exists(source), source);
        Assert.Contains("interface IReceptorConditionSource", File.ReadAllText(source), StringComparison.Ordinal);
        Assert.Contains("class ConfigSeedReceptorConditionSource", File.ReadAllText(source), StringComparison.Ordinal);

        var billingDir = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Application", "Billing");
        var forbidden = new[]
        {
            "using ArggonStores.Infrastructure",
            "ArggonStores.Infrastructure.Billing.Invoicing",
            "FakePlatformWsfeGateway",
            "IPlatformWsfeGateway",
            "WsaaLogin",
        };
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(billingDir, "*.cs", SearchOption.AllDirectories))
        {
            foreach (var line in File.ReadLines(file))
            {
                var trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("///", StringComparison.Ordinal))
                    continue;
                foreach (var token in forbidden)
                {
                    if (line.Contains(token, StringComparison.Ordinal))
                        violations.Add($"{Path.GetFileName(file)}: {token}");
                }
            }
        }

        Assert.True(violations.Count == 0,
            "Application.Billing must not bypass IReceptorConditionSource or reference WSFE adapters:\n  - " +
            string.Join("\n  - ", violations));
    }

    [Fact]
    public void BandGmvMath_HasNoLegacyUtcResolveHistoryDays()
    {
        var path = Path.Combine(RepoRoot, "src", "api", "ArggonStores.Application", "Billing", "BandGmvMath.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("ResolveArtHistoryDays", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ResolveHistoryDays(", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SubscriptionBillingDtos_DoNotExposeRawGmv30DigestField()
    {
        // Security P3 nit: processor digests/logs may record gmv30; shared DTO must not grow a raw gmv30 field.
        var path = Path.Combine(RepoRoot, "src", "shared", "ArggonStores.Shared", "Billing", "SubscriptionBillingDtos.cs");
        Assert.True(File.Exists(path), path);
        var text = File.ReadAllText(path);
        Assert.DoesNotContain("gmv30", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Gmv30", text, StringComparison.Ordinal);
    }
}
