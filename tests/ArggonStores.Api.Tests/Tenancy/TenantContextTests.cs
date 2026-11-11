using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Tests.Tenancy;

/// <summary>Unit tests for <see cref="TenantContext"/> (#1006 S1 / ADR-0008 / Security #1019).</summary>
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
    public void RunAs_SetsStore_ClearsPlatform_AuditsAtDebug()
    {
        var logger = new CapturingLogger<TenantContext>();
        var tenant = new TenantContext(logger);

        using (tenant.RunAs(StoreA, "unit-test-run-as"))
        {
            Assert.True(tenant.HasStore);
            Assert.False(tenant.IsPlatform);
            Assert.Equal(StoreA, tenant.StoreId);
        }

        Assert.Contains(
            logger.Entries,
            e => e.Level == LogLevel.Debug
                 && e.Message.Contains("AUDIT tenant-run-as", StringComparison.Ordinal)
                 && e.Message.Contains(StoreA.ToString(), StringComparison.Ordinal)
                 && e.Message.Contains("unit-test-run-as", StringComparison.Ordinal));
    }

    [Fact]
    public void RunAs_Dispose_RestoresPreviousUnset()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());

        using (tenant.RunAs(StoreA, "temporary"))
        {
            Assert.Equal(StoreA, tenant.StoreId);
        }

        Assert.False(tenant.HasStore);
        Assert.False(tenant.IsPlatform);
        Assert.Throws<InvalidOperationException>(() => _ = tenant.StoreId);
    }

    [Fact]
    public void RunAsPlatform_InsideStore_Dispose_RestoresStore_NoLeak()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());
        using (tenant.RunAs(StoreA, "request-tenant"))
        {
            Assert.Equal(StoreA, tenant.StoreId);

            using (tenant.RunAsPlatform("marketplace-search"))
            {
                Assert.False(tenant.HasStore);
                Assert.True(tenant.IsPlatform);
                Assert.Throws<InvalidOperationException>(() => _ = tenant.StoreId);
            }

            // Request tenant must be unchanged after temporary platform elevation (Security #1019 P2).
            Assert.True(tenant.HasStore);
            Assert.False(tenant.IsPlatform);
            Assert.Equal(StoreA, tenant.StoreId);
        }
    }

    [Fact]
    public void RunAs_DifferentStoreWhileSet_Throws()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());
        using (tenant.RunAs(StoreA, "first"))
        {
            var ex = Assert.Throws<InvalidOperationException>(() => tenant.RunAs(StoreB, "switch"));
            Assert.Contains("Cannot switch ITenantContext", ex.Message);
            Assert.Equal(StoreA, tenant.StoreId);
        }
    }

    [Fact]
    public void RunAs_SameStoreReentry_Allowed_DisposeRestores()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());
        using (tenant.RunAs(StoreA, "outer"))
        {
            using (tenant.RunAs(StoreA, "inner"))
            {
                Assert.Equal(StoreA, tenant.StoreId);
            }

            Assert.Equal(StoreA, tenant.StoreId);
        }

        Assert.False(tenant.HasStore);
    }

    [Fact]
    public void WebhookStyle_PerEventRunAs_DoesNotLeakToNext()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());
        using (tenant.RunAsPlatform("webhook-claim-pending"))
        {
            using (tenant.RunAs(StoreA, "webhook-process-event"))
            {
                Assert.Equal(StoreA, tenant.StoreId);
            }

            // After event A, ambient is platform again — not StoreA.
            Assert.False(tenant.HasStore);
            Assert.True(tenant.IsPlatform);

            using (tenant.RunAs(StoreB, "webhook-process-event"))
            {
                Assert.Equal(StoreB, tenant.StoreId);
            }

            Assert.False(tenant.HasStore);
            Assert.True(tenant.IsPlatform);
        }

        Assert.False(tenant.HasStore);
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
    public void RunAsPlatform_SetsPlatform_ClearsStore_StoreIdStillThrows_AuditsAtInformation()
    {
        var logger = new CapturingLogger<TenantContext>();
        var tenant = new TenantContext(logger);
        using (tenant.RunAs(StoreA, "before-platform"))
        {
            using (tenant.RunAsPlatform("unit-test-platform"))
            {
                Assert.False(tenant.HasStore);
                Assert.True(tenant.IsPlatform);
                var ex = Assert.Throws<InvalidOperationException>(() => _ = tenant.StoreId);
                Assert.Contains("No store tenant is set", ex.Message);
            }
        }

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
        using (tenant.RunAsPlatform("platform"))
        {
            using (tenant.RunAs(StoreA, "back-to-store"))
            {
                Assert.True(tenant.HasStore);
                Assert.False(tenant.IsPlatform);
                Assert.Equal(StoreA, tenant.StoreId);
            }

            Assert.True(tenant.IsPlatform);
            Assert.False(tenant.HasStore);
        }
    }

    [Fact]
    public void RunAsPlatform_RejectsBlankReason()
    {
        var tenant = new TenantContext(new CapturingLogger<TenantContext>());
        Assert.Throws<ArgumentException>(() => tenant.RunAsPlatform(" "));
        Assert.Throws<ArgumentException>(() => tenant.RunAsPlatform(""));
    }
}
