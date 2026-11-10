using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Billing;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing;

/// <summary>
/// Reviewer L-b: <see cref="SaleStoreVolumeSnapshotSource"/> must ignore another store's sales
/// in the ART window (explicit StoreId filter + tenant RunAs).
/// </summary>
public class SaleStoreVolumeSnapshotSourcePostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<SaleStoreVolumeSnapshotSourcePostgreSqlTests>>
{
    private static readonly Guid StoreA = Guid.Parse("a1168000-0000-0000-0000-00000000000a");
    private static readonly Guid StoreB = Guid.Parse("b1168000-0000-0000-0000-00000000000b");

    private readonly PostgreSqlDatabaseFixture<SaleStoreVolumeSnapshotSourcePostgreSqlTests> _fixture;

    public SaleStoreVolumeSnapshotSourcePostgreSqlTests(
        PostgreSqlDatabaseFixture<SaleStoreVolumeSnapshotSourcePostgreSqlTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task GetTrailingGmvAsync_IgnoresOtherStoreSalesInWindow()
    {
        await _fixture.ResetDatabaseAsync();

        // asOf noon ART on 2026-06-15 → window ends 2026-06-14 inclusive.
        var asOf = new DateTime(2026, 6, 15, 15, 0, 0, DateTimeKind.Utc);
        var inWindow = new DateTime(2026, 6, 10, 15, 0, 0, DateTimeKind.Utc);
        var storeCreated = asOf.AddDays(-120);

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(StoreA, "Vol A", "1 A", null, null, null, null, null, null, "vol-a-1168", storeCreated));
            seed.Stores.Add(new Store(StoreB, "Vol B", "1 B", null, null, null, null, null, null, "vol-b-1168", storeCreated));
            seed.Sales.Add(new Sale(
                Guid.Parse("a1168000-1111-0000-0000-0000000000a1"),
                Guid.Parse("a1168000-2222-0000-0000-0000000000a1"),
                StoreA, "R-A-1168", null, null,
                1000m, 210m, 1210m, 1210m, 0m,
                SaleStatus.Completed, inWindow, "pos", PaymentMethod.Cash)
            { Items = [] });
            seed.Sales.Add(new Sale(
                Guid.Parse("b1168000-1111-0000-0000-0000000000b1"),
                Guid.Parse("b1168000-2222-0000-0000-0000000000b1"),
                StoreB, "R-B-1168", null, null,
                99999m, 0m, 99999m, 99999m, 0m,
                SaleStatus.Completed, inWindow, "pos", PaymentMethod.Cash)
            { Items = [] });
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var source = new SaleStoreVolumeSnapshotSource(ctx);

        StoreVolumeSnapshot snap;
        using (tenant.RunAs(StoreA, "1168-volume-store-a"))
        {
            snap = await source.GetTrailingGmvAsync(StoreA, asOf, windowDays: 90);
        }

        Assert.Equal(1210m, snap.Gmv90Ars);
        Assert.True(snap.Gmv30DayEquivalentArs > 0m);
        Assert.DoesNotContain(99999m, new[] { snap.Gmv90Ars, snap.Gmv30DayEquivalentArs });
    }
}
