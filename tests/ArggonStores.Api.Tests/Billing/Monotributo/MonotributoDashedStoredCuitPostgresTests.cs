using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Billing.Monotributo;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArggonStores.Tests.Billing.Monotributo;

/// <summary>
/// Isolated fixture so the stored-dashes CUIT case can widen "Cuit" without
/// ALTER-ing the shared <see cref="MonotributoTripwirePostgresTests"/> database.
/// </summary>
public sealed class MonotributoDashedStoredCuitPostgresTests
    : IClassFixture<PostgreSqlDatabaseFixture<MonotributoDashedStoredCuitPostgresTests>>
{
    private const string MonoCuit = "20111111112";

    private readonly PostgreSqlDatabaseFixture<MonotributoDashedStoredCuitPostgresTests> _fixture;

    public MonotributoDashedStoredCuitPostgresTests(
        PostgreSqlDatabaseFixture<MonotributoDashedStoredCuitPostgresTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task RollingQuery_IssuerStoredWithDashes_StillMatches()
    {
        // ALTER Cuit only on this class's isolated database, never on the shared tripwire fixture.
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var (prodIssuer, _) = await SeedIssuersAsync(db, tenant, now);
        var storeId = await SeedStoreAsync(db, now);
        using (tenant.RunAs(storeId, "seed-stored-dash"))
        {
            var (subId, c, h, p) = await SeedSubChargeHookAsync(db, storeId, now, 10_000m);
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, c, h, p, prodIssuer.Id, "Production",
                10_000m, new DateOnly(2026, 5, 1), now, 11, 24);
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        try
        {
            await using (var alter = new NpgsqlCommand(
                """ALTER TABLE public."PlatformFiscalIssuers" ALTER COLUMN "Cuit" TYPE varchar(16);""",
                conn))
            {
                await alter.ExecuteNonQueryAsync();
            }

            await using (var upd = new NpgsqlCommand(
                """UPDATE public."PlatformFiscalIssuers" SET "Cuit" = '20-11111111-2' WHERE "Id" = @id;""",
                conn))
            {
                upd.Parameters.AddWithValue("id", prodIssuer.Id);
                Assert.Equal(1, await upd.ExecuteNonQueryAsync());
            }

            using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
            {
                await using var qdb = _fixture.CreateContext(tenant);
                var q = new MonotributoRollingIngresoQuery(qdb, Options.Create(Billing(MonoCuit)));
                var snap = await q.GetSnapshotAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
                Assert.True(snap.IssuerFound);
                Assert.Equal(10_000m, snap.RollingIngresoBrutoArs);
            }
        }
        finally
        {
            await using (var restore = new NpgsqlCommand(
                """
                UPDATE public."PlatformFiscalIssuers"
                SET "Cuit" = regexp_replace("Cuit", '[^0-9]', '', 'g')
                WHERE "Cuit" ~ '[^0-9]';
                """,
                conn))
            {
                await restore.ExecuteNonQueryAsync();
            }

            await using (var shrink = new NpgsqlCommand(
                """ALTER TABLE public."PlatformFiscalIssuers" ALTER COLUMN "Cuit" TYPE varchar(11);""",
                conn))
            {
                await shrink.ExecuteNonQueryAsync();
            }
        }
    }

    private async Task ResetAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var db = _fixture.CreateContext();
        if (!await db.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            db.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m,
                isSelfServe: true, DateTime.UtcNow));
            await db.SaveChangesAsync();
        }
    }

    private static TenantContext NewTenant() => new(NullLogger<TenantContext>.Instance);

    private static BillingOptions Billing(string cuit) => new()
    {
        MonotributoIssuerCuit = cuit,
        MonotributoTripwireEnabled = false,
    };

    private async Task<(PlatformFiscalIssuer Prod, PlatformFiscalIssuer Homo)> SeedIssuersAsync(
        ArggonStores.Infrastructure.Data.PosDbContext db, TenantContext tenant, DateTime now)
    {
        using (tenant.RunAsPlatform("seed-issuers"))
        {
            var prod = PlatformFiscalIssuer.Create(
                code: $"prod-{Guid.NewGuid():N}"[..20],
                cuit: MonoCuit,
                legalName: "Mono Prod",
                ivaCondition: "Monotributo",
                defaultInvoiceLetter: "C",
                defaultCbteTipo: 11,
                defaultCreditNoteCbteTipo: 13,
                manualPointOfSale: 1,
                automatedRecePointOfSale: 2,
                environment: "Production",
                issuingMode: "ManualComprobantesEnLinea",
                utcNow: now,
                isActive: true);
            var homo = PlatformFiscalIssuer.Create(
                code: $"homo-{Guid.NewGuid():N}"[..20],
                cuit: MonoCuit,
                legalName: "Mono Homo",
                ivaCondition: "Monotributo",
                defaultInvoiceLetter: "C",
                defaultCbteTipo: 11,
                defaultCreditNoteCbteTipo: 13,
                manualPointOfSale: 1,
                automatedRecePointOfSale: 2,
                environment: "Homologacion",
                issuingMode: "ManualComprobantesEnLinea",
                utcNow: now,
                isActive: true);
            db.PlatformFiscalIssuers.AddRange(prod, homo);
            await db.SaveChangesAsync();
            return (prod, homo);
        }
    }

    private async Task<Guid> SeedStoreAsync(ArggonStores.Infrastructure.Data.PosDbContext db, DateTime now, string? tag = null)
    {
        var storeId = Guid.NewGuid();
        var slug = $"m{(tag ?? "t")}{storeId:N}"[..20];
        await using var seed = _fixture.CreateContext();
        seed.Stores.Add(new Store(
            storeId, "MonoStore", "Addr", null, null, null, null, null, null, slug, now));
        await seed.SaveChangesAsync();
        return storeId;
    }

    private static async Task<(Guid SubId, Guid ChargeId, Guid HookId, string Pay)> SeedSubChargeHookAsync(
        ArggonStores.Infrastructure.Data.PosDbContext db, Guid storeId, DateTime now, decimal amount, string suffix = "a")
    {
        var pay = $"pay-{suffix}-{Guid.NewGuid():N}"[..28];
        var sub = await db.StoreSubscriptions.SingleOrDefaultAsync(s => s.StoreId == storeId);
        if (sub is null)
        {
            sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            db.StoreSubscriptions.Add(sub);
            await db.SaveChangesAsync();
        }

        var charge = SubscriptionCharge.CreateApproved(
            storeId, sub.Id, SubscriptionPlan.SeedIds.B0, amount, pay, now);
        db.SubscriptionCharges.Add(charge);
        var hook = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay, amount, now);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        return (sub.Id, charge.Id, hook.Id, pay);
    }

    private static async Task<PlatformSubscriptionInvoice> SeedAuthorizedInvoiceAsync(
        ArggonStores.Infrastructure.Data.PosDbContext db,
        Guid storeId,
        Guid subId,
        Guid chargeId,
        Guid hookId,
        string pay,
        Guid issuerId,
        string environment,
        decimal amount,
        DateOnly cbteFch,
        DateTime now,
        int cbteTipo,
        long cbteNro)
    {
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var inv = PlatformSubscriptionInvoice.CreatePending(
            storeId, subId, chargeId, hookId, pay, issuerId, environment,
            "80", "20111111112", "Receiver SA", "Monotributo", amount,
            "ManualComprobantesEnLinea", fyEnd, retain, now);
        inv.AssignNumber(cbteTipo, 1, cbteNro, now);
        inv.MarkAuthorized($"CAE-{cbteNro}", cbteFch.AddDays(10), cbteFch, null, null, now);
        db.PlatformSubscriptionInvoices.Add(inv);
        await db.SaveChangesAsync();
        return inv;
    }
}
