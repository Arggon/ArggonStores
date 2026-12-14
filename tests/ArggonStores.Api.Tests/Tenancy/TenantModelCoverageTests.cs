using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ArggonStores.Tests.Tenancy;

public class TenantModelCoverageTests
{
    private static readonly IReadOnlyDictionary<string, string> Allowlist = new Dictionary<string, string>
    {
        ["Sale"] = "every read hand-scopes by StoreId (DashboardRepository.cs:129, MerchantDataExportRepository.cs:161) and Sale.StoreId is nullable for legacy rows (Sale.cs:57)",
        ["StockMovement"] = "reads hand-scope an optional StoreId (DashboardRepository.cs:100-103, StockMovementRepository.cs:18) and StockMovement.StoreId is nullable for legacy rows (StockMovement.cs:9)",
        ["ProductPriceHistory"] = "the only read hand-scopes StoreId plus ProductId (StoreProductPriceRepository.cs:22-24) and StoreId is nullable for legacy rows (ProductPriceHistory.cs:7)",
        ["WebhookEvent"] = "webhook intake stores events before a store is resolved and the requeue worker updates them by event id across stores (WebhookEventRepository.cs:95)",
        ["User"] = "login resolves the user by username before any store is known (UserRepository.cs:16) and the dashboard joins Users for display names across stores (DashboardRepository.cs:109)",
        ["DataTransferConsent"] = "consents hang off the shared customer record and are listed and erased by CustomerId, not store (DataTransferConsentRepository.cs:22-30); StoreId is nullable (DataTransferConsent.cs:24)",
        ["MercadoPagoOAuthState"] = "the OAuth callback consumes state by StateHash before any store scope exists (MercadoPagoOAuthStateStore.cs:114-124)",
        ["OperationalPurgeStepAudit"] = "append-only audit written by the retention sweep (OperationalPurgeRepository.cs:204); nothing in src reads the step audits today",
        ["FiscalArchiveBillingCharge"] = "fiscal archive copied and verified by the platform retention job, which loads existing rows and counts them by explicit StoreId (OperationalPurgeRepository.cs:401,468)",
        ["FiscalArchiveBillingEvent"] = "fiscal archive copied and verified by the platform retention job, which loads existing rows and counts them by explicit StoreId (OperationalPurgeRepository.cs:420,469)",
        ["FiscalArchiveMpPayment"] = "fiscal archive copied and verified by the platform retention job, which loads existing rows and counts them by explicit StoreId (OperationalPurgeRepository.cs:439,470)",
        ["StoreLegalHoldEvent"] = "append-only legal hold audit guarded by a database trigger (migration 20261030172142); the purge gate reads Store.LegalHold (OperationalPurgeProcessor.cs:63) and no src code reads the event rows today",
    };

    private static readonly IReadOnlyDictionary<string, string> SharedTables = new Dictionary<string, string>
    {
        ["Product"] = "shared catalog; StoreProduct is the store-scoped view",
        ["Category"] = "shared catalog; StoreProduct links it to stores",
        ["Store"] = "the store row itself",
        ["Customer"] = "shared customer record; StoreCustomer is the store-scoped view",
        ["SubscriptionPlan"] = "shared plan catalog; StoreSubscription is the store-scoped view",
        ["MerchantAgreementDocument"] = "platform document; MerchantAgreementAcceptance is the store-scoped view",
    };

    [Fact]
    public void EveryEntityWithStoreId_IsTenantScoped_OrAllowlistedWithReason()
    {
        var model = BuildModel();

        var collidingNames = model.GetEntityTypes()
            .GroupBy(e => e.ClrType.Name)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        Assert.True(
            collidingNames.Count == 0,
            "Entity type simple names collide and the allowlist is keyed by simple name: "
            + string.Join(", ", collidingNames));

        var problems = new List<string>();
        foreach (var entityType in model.GetEntityTypes())
        {
            if (entityType.FindProperty("StoreId") is null)
            {
                continue;
            }

            var name = entityType.ClrType.Name;
            var tenantScoped = typeof(ITenantScoped).IsAssignableFrom(entityType.ClrType);

            if (Allowlist.TryGetValue(name, out var reason))
            {
                if (tenantScoped)
                {
                    problems.Add($"{name} is allowlisted but implements ITenantScoped, the entry is stale: {reason}");
                }
            }
            else if (!tenantScoped)
            {
                problems.Add($"{name} holds a StoreId but neither the tenant filter nor the allowlist covers it ({entityType.ClrType.FullName})");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void EveryITenantScopedEntity_CarriesTheTenantQueryFilter()
    {
        var model = BuildModel();

        var missing = model.GetEntityTypes()
            .Where(e => typeof(ITenantScoped).IsAssignableFrom(e.ClrType))
            .Where(e => !e.GetDeclaredQueryFilters().Any())
            .Select(e => e.ClrType.Name)
            .OrderBy(n => n)
            .ToList();

        Assert.True(
            missing.Count == 0,
            "ITenantScoped entities without a tenant query filter: " + string.Join(", ", missing));
    }

    [Fact]
    public void SharedTables_CarryNoTenantScopeMarker()
    {
        var model = BuildModel();

        var problems = new List<string>();
        foreach (var name in SharedTables.Keys)
        {
            var entityType = model.GetEntityTypes().Single(e => e.ClrType.Name == name);
            if (typeof(ITenantScoped).IsAssignableFrom(entityType.ClrType))
            {
                problems.Add($"{name} carries ITenantScoped: {SharedTables[name]}");
            }

            if (entityType.GetDeclaredQueryFilters().Any())
            {
                problems.Add($"{name} has a query filter but is a shared table: {SharedTables[name]}");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static IModel BuildModel()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql("Host=localhost;Database=tenant-model-walk;Username=postgres;Password=postgres")
            .Options;
        return new PosDbContext(options).Model;
    }
}
