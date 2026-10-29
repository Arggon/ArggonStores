using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Tests.Tenancy;

/// <summary>Unit tests for <see cref="TenantContext"/> (#1006 S1 / ADR-0008).</summary>
public class TenantContextTests
{
    private static readonly Guid StoreA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public void Default_Unset_StoreIdThrows_HasStoreFalse_IsPlatformFalse()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());

        Assert.False(tenant.HasStore);
        Assert.False(tenant.IsPlatform);
        var ex = Assert.Throws<InvalidOperationException>(() => _ = tenant.StoreId);
        Assert.Contains("No store tenant is set", ex.Message);
    }

    [Fact]
    public void RunAs_SetsStore_ClearsPlatform_Audits()
    {
        var logger = new CapturingLogger<TenantContext>();
        var tenant = new TenantContext(logger);

        tenant.RunAs(StoreA, "unit-test-run-as");

        Assert.True(tenant.HasStore);
        Assert.False(tenant.IsPlatform);
        Assert.Equal(StoreA, tenant.StoreId);
        Assert.Contains(
            logger.Entries,
            e => e.Level == LogLevel.Information
                 && e.Message.Contains("AUDIT tenant-run-as", StringComparison.Ordinal)
                 && e.Message.Contains(StoreA.ToString(), StringComparison.Ordinal)
                 && e.Message.Contains("unit-test-run-as", StringComparison.Ordinal));
    }

    [Fact]
    public void RunAs_OverwritesPreviousStore()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());
        tenant.RunAs(StoreA, "first");
        tenant.RunAs(StoreB, "overwrite");

        Assert.Equal(StoreB, tenant.StoreId);
        Assert.True(tenant.HasStore);
        Assert.False(tenant.IsPlatform);
    }

    [Fact]
    public void RunAs_RejectsEmptyGuidAndBlankReason()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());

        Assert.Throws<ArgumentException>(() => tenant.RunAs(Guid.Empty, "reason"));
        Assert.Throws<ArgumentException>(() => tenant.RunAs(StoreA, " "));
        Assert.Throws<ArgumentException>(() => tenant.RunAs(StoreA, ""));
    }

    [Fact]
    public void RunAsPlatform_SetsPlatform_ClearsStore_StoreIdStillThrows_Audits()
    {
        var logger = new CapturingLogger<TenantContext>();
        var tenant = new TenantContext(logger);
        tenant.RunAs(StoreA, "before-platform");

        tenant.RunAsPlatform("unit-test-platform");

        Assert.False(tenant.HasStore);
        Assert.True(tenant.IsPlatform);
        var ex = Assert.Throws<InvalidOperationException>(() => _ = tenant.StoreId);
        Assert.Contains("No store tenant is set", ex.Message);
        Assert.Contains(
            logger.Entries,
            e => e.Level == LogLevel.Information
                 && e.Message.Contains("AUDIT tenant-run-as-platform", StringComparison.Ordinal)
                 && e.Message.Contains("unit-test-platform", StringComparison.Ordinal));
    }

    [Fact]
    public void RunAs_AfterPlatform_ClearsPlatform()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());
        tenant.RunAsPlatform("platform");
        tenant.RunAs(StoreA, "back-to-store");

        Assert.True(tenant.HasStore);
        Assert.False(tenant.IsPlatform);
        Assert.Equal(StoreA, tenant.StoreId);
    }

    [Fact]
    public void RunAsPlatform_RejectsBlankReason()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());
        Assert.Throws<ArgumentException>(() => tenant.RunAsPlatform(" "));
        Assert.Throws<ArgumentException>(() => tenant.RunAsPlatform(""));
    }
}
