using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Billing.Monotributo;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArggonStores.Tests.Billing.Monotributo;

/// <summary>
/// Real-path Postgres coverage for #1255: rolling query filters, NC netting, audit TryAdd,
/// append-only triggers (42501), CHECK rejects, and projection MRR status rules.
/// </summary>
public sealed class MonotributoTripwirePostgresTests
    : IClassFixture<PostgreSqlDatabaseFixture<MonotributoTripwirePostgresTests>>
{
    private const string MonoCuit = "20111111112";
    private const string OtherCuit = "20999999991";
    private const string UnknownCuit = "20333333339";

    private readonly PostgreSqlDatabaseFixture<MonotributoTripwirePostgresTests> _fixture;

    public MonotributoTripwirePostgresTests(
        PostgreSqlDatabaseFixture<MonotributoTripwirePostgresTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task RollingQuery_NetsNc_AndRequiresCbteTipo11Or13()
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);

        var (prodIssuer, _) = await SeedIssuersAsync(db, tenant, now);
        var storeId = await SeedStoreAsync(db, now);
        Guid invId;
        using (tenant.RunAs(storeId, "seed-fc"))
        {
            var (subId, chargeId, hookId, pay) = await SeedSubChargeHookAsync(db, storeId, now, 10_000m);
            var inv = await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, chargeId, hookId, pay, prodIssuer.Id, "Production",
                10_000m, new DateOnly(2026, 6, 1), now, cbteTipo: 11, cbteNro: 1);
            invId = inv.Id;

            // Second authorized Factura C (5k) so the net is 10k+5k-3k NC.
            var (_, charge2, hook2, pay2) = await SeedSubChargeHookAsync(db, storeId, now, 5_000m, suffix: "b");
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, charge2, hook2, pay2, prodIssuer.Id, "Production",
                5_000m, new DateOnly(2026, 6, 2), now, cbteTipo: 11, cbteNro: 2);

            var nc = PlatformSubscriptionCreditNote.CreatePending(
                storeId, invId, prodIssuer.Id, "Production",
                PlatformSubscriptionCreditNoteReason.Refund, 3_000m, "ManualComprobantesEnLinea",
                new DateOnly(now.Year, 12, 31), FiscalArchiveGuards.ComputeRetainUntil(new DateOnly(now.Year, 12, 31), 10), now);
            nc.AssignNumber(13, 1, 9001, now);
            nc.MarkAuthorized("CAE-NC", DateOnly.FromDateTime(now.AddDays(10)), new DateOnly(2026, 6, 3), null, null, now);
            db.PlatformSubscriptionCreditNotes.Add(nc);
            await db.SaveChangesAsync();
        }

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoRollingIngresoQuery(db, Options.Create(Billing(MonoCuit)));
            var snap = await q.GetSnapshotAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            Assert.True(snap.IssuerFound);
            Assert.Equal(12_000m, snap.RollingIngresoBrutoArs); // 10k+5k - 3k
            Assert.Equal(new DateOnly(2026, 6, 1), snap.FirstAuthorizedCbteFchArt);
        }
    }

    [Fact]
    public async Task RollingQuery_ExcludesHomologacionAndOtherCuit()
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var (prodIssuer, homoIssuer) = await SeedIssuersAsync(db, tenant, now);

        // Inactive Production issuer with other CUIT (unique-active-per-env still holds).
        PlatformFiscalIssuer otherIssuer;
        using (tenant.RunAsPlatform("seed-other-issuer"))
        {
            otherIssuer = PlatformFiscalIssuer.Create(
                code: $"other-{Guid.NewGuid():N}"[..20],
                cuit: OtherCuit,
                legalName: "Other CUIT",
                ivaCondition: "Monotributo",
                defaultInvoiceLetter: "C",
                defaultCbteTipo: 11,
                defaultCreditNoteCbteTipo: 13,
                manualPointOfSale: 3,
                automatedRecePointOfSale: 4,
                environment: "Production",
                issuingMode: "ManualComprobantesEnLinea",
                utcNow: now,
                isActive: false);
            db.PlatformFiscalIssuers.Add(otherIssuer);
            await db.SaveChangesAsync();
        }

        var storeId = await SeedStoreAsync(db, now);
        using (tenant.RunAs(storeId, "seed-mixed"))
        {
            var (subId, c1, h1, p1) = await SeedSubChargeHookAsync(db, storeId, now, 10_000m, "p");
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, c1, h1, p1, prodIssuer.Id, "Production",
                10_000m, new DateOnly(2026, 5, 1), now, 11, 10);

            var (subId2, c2, h2, p2) = await SeedSubChargeHookAsync(db, storeId, now, 7_000m, "h");
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId2, c2, h2, p2, homoIssuer.Id, "Homologacion",
                7_000m, new DateOnly(2026, 5, 2), now, 11, 11);

            var (subId3, c3, h3, p3) = await SeedSubChargeHookAsync(db, storeId, now, 4_000m, "o");
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId3, c3, h3, p3, otherIssuer.Id, "Production",
                4_000m, new DateOnly(2026, 5, 3), now, 11, 12);
        }

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoRollingIngresoQuery(db, Options.Create(Billing(MonoCuit)));
            var snap = await q.GetSnapshotAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            Assert.Equal(10_000m, snap.RollingIngresoBrutoArs);
        }
    }

    [Fact]
    public async Task RollingQuery_AnniversaryWindow_CountsTwelveNotThirteen()
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var (prodIssuer, _) = await SeedIssuersAsync(db, tenant, now);
        var storeId = await SeedStoreAsync(db, now);
        var eval = new DateOnly(2026, 11, 9);
        var (from, to) = MonotributoArtCalendar.Rolling12MonthWindow(eval);
        Assert.Equal(new DateOnly(2025, 11, 10), from);

        using (tenant.RunAs(storeId, "seed-anniv"))
        {
            // 13 monthly invoices on day-9 from 2025-11-09 through 2026-11-09.
            for (var i = 0; i <= 12; i++)
            {
                var fch = new DateOnly(2025, 11, 9).AddMonths(i);
                var (subId, c, h, p) = await SeedSubChargeHookAsync(db, storeId, now, 1_000m, $"a{i}");
                await SeedAuthorizedInvoiceAsync(
                    db, storeId, subId, c, h, p, prodIssuer.Id, "Production",
                    1_000m, fch, now, 11, 100 + i);
            }
        }

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoRollingIngresoQuery(db, Options.Create(Billing(MonoCuit)));
            var snap = await q.GetSnapshotAsync(from, to);
            Assert.Equal(12_000m, snap.RollingIngresoBrutoArs); // excludes 2025-11-09
        }
    }

    [Fact]
    public async Task Audit_TryAdd_DuplicateReturnsFalse_UpdateDeleteRaise42501()
    {
        await ResetAsync();
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var repo = new MonotributoTripwireAuditRepository(db);
        var now = DateTime.UtcNow;
        var art = new DateOnly(2026, 11, 9);

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var a = MonotributoTripwireAudit.Create(
                art, MonotributoTripwireAudit.Tracks.Recategorization, MonotributoTripwireAudit.Levels.Watch,
                MonotributoDefaults.RecategorizationCapLabel, MonotributoDefaults.RecategorizationCapArs,
                8_406_587.32m, 0.7m, art.AddMonths(-12).AddDays(1), art, now);
            Assert.True(await repo.TryAddAsync(a));

            var dup = MonotributoTripwireAudit.Create(
                art, MonotributoTripwireAudit.Tracks.Recategorization, MonotributoTripwireAudit.Levels.Watch,
                MonotributoDefaults.RecategorizationCapLabel, MonotributoDefaults.RecategorizationCapArs,
                8_406_587.32m, 0.7m, art.AddMonths(-12).AddDays(1), art, now);
            Assert.False(await repo.TryAddAsync(dup));
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await AssertSqlState42501Async(conn, """UPDATE "MonotributoTripwireAudits" SET "CapLabel" = 'x' WHERE true;""");
        await AssertSqlState42501Async(conn, """DELETE FROM "MonotributoTripwireAudits" WHERE true;""");
        await AssertSqlState42501Async(conn, """TRUNCATE "MonotributoTripwireAudits";""");

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT tg.tgname, tg.tgenabled
            FROM pg_trigger tg
            WHERE tg.tgrelid = 'public."MonotributoTripwireAudits"'::regclass
              AND NOT tg.tgisinternal
              AND tg.tgname IN (
                  'trg_MonotributoTripwireAudits_append_only',
                  'trg_MonotributoTripwireAudits_no_truncate')
            """,
            conn))
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            var found = new Dictionary<string, char>(StringComparer.Ordinal);
            while (await reader.ReadAsync())
                found[reader.GetString(0)] = reader.GetFieldValue<char>(1);
            Assert.Equal(2, found.Count);
            Assert.All(found.Values, enabled => Assert.NotEqual('D', enabled));
        }
    }

    [Fact]
    public async Task Audit_CheckConstraints_RejectInvalidTrackLevelAndAmounts()
    {
        await ResetAsync();
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        var sql = """
            INSERT INTO "MonotributoTripwireAudits"
            ("Id","EvaluationDateArt","Track","Level","CapLabel","CapArs","MetricValueArs","Ratio",
             "WindowFromArt","WindowToArt","IsProjection","IsAnnualized","MonthsOfHistory","CreatedAtUtc")
            VALUES (@id, DATE '2026-11-09', @track, @level, 'A 2026-08', @cap, @metric, @ratio,
                    DATE '2025-11-10', DATE '2026-11-09', false, false, @months, now());
            """;

        await AssertCheckViolationAsync(conn, sql, "not-a-track", "watch", 1m, 1m, 0.1m, DBNull.Value);

        await AssertCheckViolationAsync(conn, sql, "recategorization", "critical", 1m, 1m, 0.1m, DBNull.Value);

        await AssertCheckViolationAsync(conn, sql, "recategorization", "watch", 0m, 1m, 0.1m, DBNull.Value);

        await AssertCheckViolationAsync(conn, sql, "recategorization", "watch", 1m, 1m, 0.1m, 0.5m);

        // 'none' is a recorded clear and must be accepted by the CHECK.
        await using (var cmd = new NpgsqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("id", Guid.NewGuid());
            cmd.Parameters.AddWithValue("track", "recategorization");
            cmd.Parameters.AddWithValue("level", "none");
            cmd.Parameters.AddWithValue("cap", 1m);
            cmd.Parameters.AddWithValue("metric", 0m);
            cmd.Parameters.AddWithValue("ratio", 0m);
            cmd.Parameters.AddWithValue("months", DBNull.Value);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
    }

    [Fact]
    public async Task PayingMrr_IncludesActiveAndPastDueInGrace_ExcludesReadOnlyTrialSuspendedCancelled()
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);

        // Plans are seeded by migrations.
        var b0 = await db.SubscriptionPlans.AsNoTracking()
            .SingleAsync(p => p.Id == SubscriptionPlan.SeedIds.B0);

        async Task<Guid> SeedSub(SubscriptionStatus status, DateTime? graceStarted, string tag)
        {
            var storeId = await SeedStoreAsync(db, now, tag);
            using (tenant.RunAs(storeId, $"sub-{tag}"))
            {
                var sub = StoreSubscription.CreateTrial(storeId, now.AddDays(-40), SubscriptionPlan.SeedIds.B0);
                db.StoreSubscriptions.Add(sub);
                await db.SaveChangesAsync();
                if (status == SubscriptionStatus.Active)
                {
                    sub.ActivateFromTrialWithPeriod(now.AddDays(-30), now.AddDays(-30), now.AddDays(335));
                }
                else if (status == SubscriptionStatus.PastDue)
                {
                    sub.ActivateFromTrialWithPeriod(now.AddDays(-30), now.AddDays(-30), now.AddDays(335));
                    sub.EnterPastDue(graceStarted ?? now.AddDays(-3), now);
                }
                else if (status == SubscriptionStatus.ReadOnly)
                {
                    sub.ActivateFromTrialWithPeriod(now.AddDays(-30), now.AddDays(-30), now.AddDays(335));
                    sub.EnterPastDue(now.AddDays(-20), now.AddDays(-20));
                    sub.EnterReadOnly(now);
                }
                else if (status == SubscriptionStatus.Suspended)
                {
                    sub.ActivateFromTrialWithPeriod(now.AddDays(-30), now.AddDays(-30), now.AddDays(335));
                    sub.EnterPastDue(now.AddDays(-40), now.AddDays(-40));
                    sub.EnterReadOnly(now.AddDays(-25));
                    sub.EnterSuspended(now);
                }
                else if (status == SubscriptionStatus.Cancelled)
                {
                    sub.ActivateFromTrialWithPeriod(now.AddDays(-30), now.AddDays(-30), now.AddDays(335));
                    sub.CancelFromMercadoPago(now);
                }
                // Trial: leave as created
                await db.SaveChangesAsync();
                return storeId;
            }
        }

        await SeedSub(SubscriptionStatus.Active, null, "act");
        await SeedSub(SubscriptionStatus.PastDue, now.AddDays(-3), "pd-in"); // within 10d grace
        await SeedSub(SubscriptionStatus.PastDue, now.AddDays(-12), "pd-out"); // outside grace
        await SeedSub(SubscriptionStatus.ReadOnly, null, "ro");
        await SeedSub(SubscriptionStatus.Trial, null, "tr");
        await SeedSub(SubscriptionStatus.Suspended, null, "su");
        await SeedSub(SubscriptionStatus.Cancelled, null, "ca");

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoPayingMrrQuery(
                db,
                Options.Create(new BillingOptions { PastDueGraceDays = 10 }),
                new FakeTime(now));
            var mrr = await q.SumPayingMrrArsAsync();
            // Active + PastDue-in-grace only
            Assert.Equal(decimal.Round(b0.AmountArs * 2m, 2), mrr);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("201111111")]
    [InlineData("2011111111A")]
    public async Task RollingQuery_EmptyOrInvalidCuit_ReturnsZeroAndDoesNotSum(string cuit)
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var (prodIssuer, _) = await SeedIssuersAsync(db, tenant, now);
        var storeId = await SeedStoreAsync(db, now);
        using (tenant.RunAs(storeId, "seed-empty-cuit"))
        {
            var (subId, c, h, p) = await SeedSubChargeHookAsync(db, storeId, now, 10_000m);
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, c, h, p, prodIssuer.Id, "Production",
                10_000m, new DateOnly(2026, 5, 1), now, 11, 21);
        }

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoRollingIngresoQuery(db, Options.Create(Billing(cuit)));
            var snap = await q.GetSnapshotAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            Assert.False(snap.IssuerFound);
            Assert.Equal(0m, snap.RollingIngresoBrutoArs);
            Assert.Null(snap.FirstAuthorizedCbteFchArt);
        }
    }

    [Fact]
    public async Task RollingQuery_DashedCuit_StillFiltersToThatIssuer()
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var (prodIssuer, _) = await SeedIssuersAsync(db, tenant, now);
        var storeId = await SeedStoreAsync(db, now);
        using (tenant.RunAs(storeId, "seed-dash-cuit"))
        {
            var (subId, c, h, p) = await SeedSubChargeHookAsync(db, storeId, now, 10_000m);
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, c, h, p, prodIssuer.Id, "Production",
                10_000m, new DateOnly(2026, 5, 1), now, 11, 22);
        }

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoRollingIngresoQuery(db, Options.Create(Billing("20-11111111-2")));
            var snap = await q.GetSnapshotAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            Assert.True(snap.IssuerFound);
            Assert.Equal(10_000m, snap.RollingIngresoBrutoArs);
        }
    }

    [Fact]
    public async Task RollingQuery_UnknownWellFormedCuit_ReturnsIssuerNotFound()
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var (prodIssuer, _) = await SeedIssuersAsync(db, tenant, now);
        var storeId = await SeedStoreAsync(db, now);
        using (tenant.RunAs(storeId, "seed-unknown-cuit"))
        {
            var (subId, c, h, p) = await SeedSubChargeHookAsync(db, storeId, now, 10_000m);
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, c, h, p, prodIssuer.Id, "Production",
                10_000m, new DateOnly(2026, 5, 1), now, 11, 23);
        }

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoRollingIngresoQuery(db, Options.Create(Billing(UnknownCuit)));
            var snap = await q.GetSnapshotAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            Assert.False(snap.IssuerFound);
            Assert.Equal(0m, snap.RollingIngresoBrutoArs);
            Assert.Null(snap.FirstAuthorizedCbteFchArt);
        }
    }

    [Fact]
    public async Task RollingQuery_IssuerStoredWithDashes_StillMatches()
    {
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

    [Fact]
    public async Task Sweep_UnknownWellFormedCuit_Skips_DoesNotWriteAudit_DoesNotClearWatch()
    {
        await ResetAsync();
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var (prodIssuer, _) = await SeedIssuersAsync(db, tenant, now);
        var storeId = await SeedStoreAsync(db, now);
        using (tenant.RunAs(storeId, "seed-unknown-sweep"))
        {
            var (subId, c, h, p) = await SeedSubChargeHookAsync(db, storeId, now, 10_000m);
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, c, h, p, prodIssuer.Id, "Production",
                10_000m, new DateOnly(2026, 5, 1), now, 11, 25);
        }

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var repo = new MonotributoTripwireAuditRepository(db);
            var prior = MonotributoTripwireAudit.Create(
                new DateOnly(2026, 11, 8),
                MonotributoTripwireAudit.Tracks.Recategorization,
                MonotributoTripwireAudit.Levels.Watch,
                MonotributoDefaults.RecategorizationCapLabel,
                MonotributoDefaults.RecategorizationCapArs,
                8_406_587.32m, 0.7m,
                new DateOnly(2025, 11, 9), new DateOnly(2026, 11, 8), now);
            Assert.True(await repo.TryAddAsync(prior));

            var options = new BillingOptions
            {
                MonotributoTripwireEnabled = true,
                MonotributoIssuerCuit = UnknownCuit,
                MonotributoCapArs = MonotributoDefaults.RecategorizationCapArs,
                MonotributoCapLabel = MonotributoDefaults.RecategorizationCapLabel,
                MonotributoExitCapArs = MonotributoDefaults.RegimeExitCapArs,
                MonotributoExitCapLabel = MonotributoDefaults.RegimeExitCapLabel,
                MonotributoWatchRatio = MonotributoDefaults.WatchRatio,
                MonotributoUrgentRatio = MonotributoDefaults.UrgentRatio,
                MonotributoTripwireProjectionEnabled = false,
            };
            var log = new CapturingLogger<MonotributoTripwireTracker>();
            var time = new FakeTime(now);
            var sut = new MonotributoTripwireTracker(
                Options.Create(options),
                new MonotributoRollingIngresoQuery(db, Options.Create(options)),
                new MonotributoPayingMrrQuery(db, Options.Create(options), time),
                repo,
                time,
                log);

            Assert.Equal(0, await sut.SweepAsync());
            Assert.Contains(
                log.Entries,
                e => e.Level == LogLevel.Error
                     && e.Message == "monotributo tripwire skipped: issuer not found");
            Assert.DoesNotContain(log.Entries, e => e.Message.Contains(UnknownCuit, StringComparison.Ordinal));

            Assert.Equal(1, await db.Set<MonotributoTripwireAudit>().CountAsync());
            Assert.Empty(await db.Set<MonotributoTripwireAudit>()
                .Where(a => a.Level == MonotributoTripwireAudit.Levels.None)
                .ToListAsync());
            var latest = await repo.GetLatestForTrackAsync(MonotributoTripwireAudit.Tracks.Recategorization);
            Assert.True(latest.HasValue);
            Assert.Equal(MonotributoTripwireAudit.Levels.Watch, latest.Value.Level);
        }
    }

    [Fact]
    public async Task RollingQuery_InactiveSameCuitIssuer_InvoicesStillCount()
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var (prodIssuer, _) = await SeedIssuersAsync(db, tenant, now);

        PlatformFiscalIssuer inactive;
        using (tenant.RunAsPlatform("seed-inactive-same-cuit"))
        {
            inactive = PlatformFiscalIssuer.Create(
                code: $"old-{Guid.NewGuid():N}"[..20],
                cuit: MonoCuit,
                legalName: "Mono Prod rotated",
                ivaCondition: "Monotributo",
                defaultInvoiceLetter: "C",
                defaultCbteTipo: 11,
                defaultCreditNoteCbteTipo: 13,
                manualPointOfSale: 5,
                automatedRecePointOfSale: 6,
                environment: "Production",
                issuingMode: "ManualComprobantesEnLinea",
                utcNow: now,
                isActive: false);
            db.PlatformFiscalIssuers.Add(inactive);
            await db.SaveChangesAsync();
        }

        var storeId = await SeedStoreAsync(db, now);
        using (tenant.RunAs(storeId, "seed-inactive-inv"))
        {
            var (subId, c1, h1, p1) = await SeedSubChargeHookAsync(db, storeId, now, 10_000m, "act");
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, c1, h1, p1, prodIssuer.Id, "Production",
                10_000m, new DateOnly(2026, 5, 1), now, 11, 30);
            var (_, c2, h2, p2) = await SeedSubChargeHookAsync(db, storeId, now, 4_000m, "old");
            await SeedAuthorizedInvoiceAsync(
                db, storeId, subId, c2, h2, p2, inactive.Id, "Production",
                4_000m, new DateOnly(2026, 5, 2), now, 11, 31);
        }

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoRollingIngresoQuery(db, Options.Create(Billing(MonoCuit)));
            var snap = await q.GetSnapshotAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            Assert.Equal(14_000m, snap.RollingIngresoBrutoArs);
        }
    }

    [Fact]
    public async Task RollingQuery_ExcludesRejectedFailedPendingWrongTipo_AndSumsSecondStore()
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var (prodIssuer, _) = await SeedIssuersAsync(db, tenant, now);
        var storeA = await SeedStoreAsync(db, now, "sa");
        var storeB = await SeedStoreAsync(db, now, "sb");

        using (tenant.RunAs(storeA, "seed-exclusions"))
        {
            var (subId, c1, h1, p1) = await SeedSubChargeHookAsync(db, storeA, now, 10_000m, "ok");
            await SeedAuthorizedInvoiceAsync(
                db, storeA, subId, c1, h1, p1, prodIssuer.Id, "Production",
                10_000m, new DateOnly(2026, 6, 1), now, 11, 40);

            var (_, cRej, hRej, pRej) = await SeedSubChargeHookAsync(db, storeA, now, 3_000m, "rj");
            await SeedNonAuthorizedInvoiceAsync(
                db, storeA, subId, cRej, hRej, pRej, prodIssuer.Id, 3_000m, now,
                PlatformSubscriptionInvoiceStatus.Rejected);

            var (_, cFail, hFail, pFail) = await SeedSubChargeHookAsync(db, storeA, now, 2_000m, "fl");
            await SeedNonAuthorizedInvoiceAsync(
                db, storeA, subId, cFail, hFail, pFail, prodIssuer.Id, 2_000m, now,
                PlatformSubscriptionInvoiceStatus.Failed);

            var (_, cPend, hPend, pPend) = await SeedSubChargeHookAsync(db, storeA, now, 6_000m, "pm");
            await SeedNonAuthorizedInvoiceAsync(
                db, storeA, subId, cPend, hPend, pPend, prodIssuer.Id, 6_000m, now,
                PlatformSubscriptionInvoiceStatus.PendingManual, cbteTipo: 11, cbteNro: 42);

            var (_, cWrong, hWrong, pWrong) = await SeedSubChargeHookAsync(db, storeA, now, 9_000m, "wt");
            await SeedAuthorizedInvoiceAsync(
                db, storeA, subId, cWrong, hWrong, pWrong, prodIssuer.Id, "Production",
                9_000m, new DateOnly(2026, 6, 2), now, 1, 43);
        }

        using (tenant.RunAs(storeB, "seed-store-b"))
        {
            var (subB, cB, hB, pB) = await SeedSubChargeHookAsync(db, storeB, now, 8_000m, "b");
            await SeedAuthorizedInvoiceAsync(
                db, storeB, subB, cB, hB, pB, prodIssuer.Id, "Production",
                8_000m, new DateOnly(2026, 6, 3), now, 11, 44);
        }

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoRollingIngresoQuery(db, Options.Create(Billing(MonoCuit)));
            var snap = await q.GetSnapshotAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
            Assert.Equal(18_000m, snap.RollingIngresoBrutoArs); // 10k store A + 8k store B
        }
    }

    [Fact]
    public async Task PayingMrr_GraceBoundary_Includes9d23h_ExcludesExactly10d()
    {
        await ResetAsync();
        var now = DateTime.UtcNow;
        var tenant = NewTenant();
        await using var db = _fixture.CreateContext(tenant);
        var b0 = await db.SubscriptionPlans.AsNoTracking()
            .SingleAsync(p => p.Id == SubscriptionPlan.SeedIds.B0);

        async Task SeedPastDue(TimeSpan age, string tag)
        {
            var storeId = await SeedStoreAsync(db, now, tag);
            using (tenant.RunAs(storeId, $"sub-{tag}"))
            {
                var sub = StoreSubscription.CreateTrial(storeId, now.AddDays(-40), SubscriptionPlan.SeedIds.B0);
                db.StoreSubscriptions.Add(sub);
                await db.SaveChangesAsync();
                sub.ActivateFromTrialWithPeriod(now.AddDays(-30), now.AddDays(-30), now.AddDays(335));
                sub.EnterPastDue(now - age, now);
                await db.SaveChangesAsync();
            }
        }

        // PastDueGraceDays is a right-open window: now < GraceStartedAt + 10d.
        // 9d23h is still inside grace; exactly 10d is not.
        await SeedPastDue(TimeSpan.FromDays(10) - TimeSpan.FromHours(1), "g9");
        await SeedPastDue(TimeSpan.FromDays(10), "g10");

        using (tenant.RunAsPlatform(MonotributoTripwireTracker.PlatformSweepReason))
        {
            var q = new MonotributoPayingMrrQuery(
                db,
                Options.Create(new BillingOptions { PastDueGraceDays = 10 }),
                new FakeTime(now));
            var mrr = await q.SumPayingMrrArsAsync();
            Assert.Equal(decimal.Round(b0.AmountArs, 2), mrr);
        }
    }

    private static async Task AssertCheckViolationAsync(
        NpgsqlConnection conn,
        string sql,
        string track,
        string level,
        decimal cap,
        decimal metric,
        decimal ratio,
        object months)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("id", Guid.NewGuid());
            cmd.Parameters.AddWithValue("track", track);
            cmd.Parameters.AddWithValue("level", level);
            cmd.Parameters.AddWithValue("cap", cap);
            cmd.Parameters.AddWithValue("metric", metric);
            cmd.Parameters.AddWithValue("ratio", ratio);
            cmd.Parameters.AddWithValue("months", months);
            await cmd.ExecuteNonQueryAsync();
        });
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    private static async Task AssertSqlState42501Async(NpgsqlConnection conn, string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var cmd = new NpgsqlCommand(sql, conn);
            await cmd.ExecuteNonQueryAsync();
        });
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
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
        Infrastructure.Data.PosDbContext db, TenantContext tenant, DateTime now)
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

    private async Task<Guid> SeedStoreAsync(Infrastructure.Data.PosDbContext db, DateTime now, string? tag = null)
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
        Infrastructure.Data.PosDbContext db, Guid storeId, DateTime now, decimal amount, string suffix = "a")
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
        Infrastructure.Data.PosDbContext db,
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

    private static async Task SeedNonAuthorizedInvoiceAsync(
        Infrastructure.Data.PosDbContext db,
        Guid storeId,
        Guid subId,
        Guid chargeId,
        Guid hookId,
        string pay,
        Guid issuerId,
        decimal amount,
        DateTime now,
        PlatformSubscriptionInvoiceStatus status,
        int? cbteTipo = null,
        long? cbteNro = null)
    {
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var inv = PlatformSubscriptionInvoice.CreatePending(
            storeId, subId, chargeId, hookId, pay, issuerId, "Production",
            "80", "20111111112", "Receiver SA", "Monotributo", amount,
            "ManualComprobantesEnLinea", fyEnd, retain, now, status);
        if (cbteTipo is { } tipo && cbteNro is { } nro)
            inv.AssignNumber(tipo, 1, nro, now);
        db.PlatformSubscriptionInvoices.Add(inv);
        await db.SaveChangesAsync();
    }

    private sealed class FakeTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }
}
