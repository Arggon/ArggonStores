namespace ArggonStores.Tests.Build;

/// <summary>#748 / ADR-0008: reconcile pay path must not elevate or bypass tenant filters.</summary>
public class MercadoPagoReconcileArchitectureTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void Reconciler_HasNoRunAsPlatform_OrIgnoreQueryFilters()
    {
        var path = Path.Combine(RepoRoot, "src/api/ArggonStores.Application/Orders/MercadoPagoOrderReconciler.cs");
        Assert.True(File.Exists(path), path);
        var text = File.ReadAllText(path);
        Assert.DoesNotContain("RunAsPlatform", text, StringComparison.Ordinal);
        Assert.DoesNotContain("IgnoreQueryFilters", text, StringComparison.Ordinal);
    }

    [Fact]
    public void HostedService_OnlyPlatformReason_IsCandidateSweep()
    {
        var path = Path.Combine(RepoRoot, "src/api/ArggonStores.Api/Services/MercadoPagoOrderReconcileService.cs");
        Assert.True(File.Exists(path), path);
        var text = File.ReadAllText(path);
        Assert.Contains("mp-order-reconcile-candidate-sweep", text, StringComparison.Ordinal);
        Assert.DoesNotContain("IgnoreQueryFilters", text, StringComparison.Ordinal);
        // Pay path is in the reconciler; hosted service must not call UpdatePaymentStatusAsync.
        Assert.DoesNotContain("UpdatePaymentStatusAsync", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Allowlist_IncludesReconcileService()
    {
        var path = Path.Combine(RepoRoot, "tests/ArggonStores.Api.Tests/Build/RunAsPlatformAllowlistTests.cs");
        var text = File.ReadAllText(path);
        Assert.Contains(
            "src/api/ArggonStores.Api/Services/MercadoPagoOrderReconcileService.cs",
            text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void CandidateQuery_FiltersCardPendingPayment_Only()
    {
        var path = Path.Combine(RepoRoot, "src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs");
        var text = File.ReadAllText(path);
        Assert.Contains("ListPendingCardOrderIdsForReconcileAsync", text, StringComparison.Ordinal);
        Assert.Contains("PaymentMethod.Card", text, StringComparison.Ordinal);
        Assert.Contains("EcommerceOrderStatus.PendingPayment", text, StringComparison.Ordinal);
        Assert.Contains("OrderBy(o => o.CreatedAt)", text, StringComparison.Ordinal);
        Assert.Contains(".Take(take)", text, StringComparison.Ordinal);
    }
}
