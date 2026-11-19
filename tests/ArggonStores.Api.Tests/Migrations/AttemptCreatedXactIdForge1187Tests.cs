using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #1187 regression for QA's #1170 r5 Medium: arggon_app pre-seeded <c>CreatedXactId</c> with a
/// predicted (or stale) xid so a later, separate transaction could release <c>CbteNro</c> with no
/// same-transaction attempt. The BEFORE INSERT trigger must overwrite the supplied value with the
/// inserting transaction's <c>pg_current_xact_id()</c>, on both attempt tables.
/// </summary>
[RequiresUnmigratedDatabase]
public class AttemptCreatedXactIdForge1187Tests
    : IClassFixture<PostgreSqlDatabaseFixture<AttemptCreatedXactIdForge1187Tests>>
{
    private readonly PostgreSqlDatabaseFixture<AttemptCreatedXactIdForge1187Tests> _fixture;

    public AttemptCreatedXactIdForge1187Tests(
        PostgreSqlDatabaseFixture<AttemptCreatedXactIdForge1187Tests> fixture) =>
        _fixture = fixture;

    private sealed record Target(string Table, string ParentTable, string ParentFk, Guid StoreId, Guid ParentId, long CbteNro);

    [Fact]
    public async Task AppRole_ExplicitCreatedXactId_IsOverridden_AndCannotPreSatisfyRelease_Invoice()
    {
        var (storeId, invoiceId, _) = await SeedAsync(9101, 9102, 9103);
        await AssertForgeBlockedAsync(new Target(
            "PlatformSubscriptionInvoiceAttempts", "PlatformSubscriptionInvoices", "InvoiceId",
            storeId, invoiceId, 9101));
    }

    [Fact]
    public async Task AppRole_ExplicitCreatedXactId_IsOverridden_AndCannotPreSatisfyRelease_CreditNote()
    {
        var (storeId, _, creditNoteId) = await SeedAsync(9201, 9202, 9203);
        await AssertForgeBlockedAsync(new Target(
            "PlatformSubscriptionCreditNoteAttempts", "PlatformSubscriptionCreditNotes", "CreditNoteId",
            storeId, creditNoteId, 9203));
    }

    [Fact]
    public async Task ForceTrigger_IsBeforeInsertRow_OnBothAttemptTables()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT count(*)
              FROM pg_trigger tg
              JOIN pg_proc p ON p.oid = tg.tgfoid
             WHERE tg.tgrelid IN ('public."PlatformSubscriptionInvoiceAttempts"'::regclass,
                                  'public."PlatformSubscriptionCreditNoteAttempts"'::regclass)
               AND NOT tg.tgisinternal
               AND tg.tgenabled = 'O'
               AND (tg.tgtype & 7) = 7
               AND p.proname = 'platform_subscription_attempt_force_created_xact_id';
            """, conn);
        Assert.Equal(2L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    private async Task AssertForgeBlockedAsync(Target t)
    {
        var (app, login) = await OpenAppAsync();
        await using (app)
        {
            // Sanity: the connection really is the app login (member of arggon_app), not the owner.
            await using (var who = new NpgsqlCommand(
                "SELECT current_user, pg_has_role(current_user, 'arggon_app', 'member');", app))
            await using (var r = await who.ExecuteReaderAsync())
            {
                Assert.True(await r.ReadAsync());
                Assert.Equal(login, r.GetString(0));
                Assert.True(r.GetBoolean(1));
            }

            // QA repro step 2 (txn A): insert with CreatedXactId = predicted next xid, and a second
            // row with a stale xid. Both must be stored as txn A's own xid.
            string txnAXid;
            await using (var tx = await app.BeginTransactionAsync())
            {
                await BindStoreAsync(app, tx, t.StoreId);
                txnAXid = await ScalarTextAsync(app, tx, "SELECT pg_current_xact_id()::text;");
                var predicted = await InsertAttemptAsync(
                    app, tx, t, "forge-next", "(pg_current_xact_id()::text::bigint + 1)::text::xid8");
                var stale = await InsertAttemptAsync(app, tx, t, "forge-stale", "'3'::xid8");
                Assert.Equal(txnAXid, predicted);
                Assert.Equal(txnAXid, stale);
                await tx.CommitAsync();
            }

            // Stored values, read after commit as owner.
            await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
            {
                await owner.OpenAsync();
                await using var sel = new NpgsqlCommand(
                    $"""
                    SELECT array_agg(DISTINCT "CreatedXactId"::text)
                      FROM public."{t.Table}"
                     WHERE "{t.ParentFk}" = @p AND "AttemptKey" LIKE 'forge-%';
                    """, owner);
                sel.Parameters.AddWithValue("p", t.ParentId);
                var stored = (string[])(await sel.ExecuteScalarAsync())!;
                Assert.Equal(new[] { txnAXid }, stored);
            }

            // QA repro step 3 (txn B): release N with no same-txn attempt — must be refused.
            await using (var tx = await app.BeginTransactionAsync())
            {
                await BindStoreAsync(app, tx, t.StoreId);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => ReleaseAsync(app, tx, t));
                Assert.Equal("23514", ex.SqlState);
                Assert.Contains("attempt", ex.MessageText, StringComparison.OrdinalIgnoreCase);
                await tx.RollbackAsync();
            }

            // Control: a stale explicit value in the SAME txn is overridden to this txn, so the
            // legitimate release path still works.
            await using (var tx = await app.BeginTransactionAsync())
            {
                await BindStoreAsync(app, tx, t.StoreId);
                var txnCXid = await ScalarTextAsync(app, tx, "SELECT pg_current_xact_id()::text;");
                var forced = await InsertAttemptAsync(app, tx, t, "same-txn", $"'{txnAXid}'::xid8");
                Assert.Equal(txnCXid, forced);
                Assert.NotEqual(txnAXid, txnCXid);
                Assert.Equal(1, await ReleaseAsync(app, tx, t));
                await tx.RollbackAsync();
            }
        }
    }

    private static async Task<string> InsertAttemptAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Target t, string key, string createdXactIdSql)
    {
        await using var cmd = new NpgsqlCommand(
            $"""
            INSERT INTO public."{t.Table}"
                ("Id", "StoreId", "{t.ParentFk}", "AttemptKey", "AttemptedCbteNro", "Outcome", "ReasonCode",
                 "ConsultResponseXml", "FiscalYearEnd", "RetainUntil", "CreatedAt", "CreatedXactId")
            VALUES (gen_random_uuid(), @s, @p, @k, @n, 2, 4, '<not-found/>', @fye, @ret, now(), {createdXactIdSql})
            RETURNING "CreatedXactId"::text;
            """, conn, tx);
        var fye = new DateOnly(DateTime.UtcNow.Year, 12, 31);
        cmd.Parameters.AddWithValue("s", t.StoreId);
        cmd.Parameters.AddWithValue("p", t.ParentId);
        cmd.Parameters.AddWithValue("k", key);
        cmd.Parameters.AddWithValue("n", t.CbteNro);
        cmd.Parameters.AddWithValue("fye", fye);
        cmd.Parameters.AddWithValue("ret", FiscalArchiveGuards.ComputeRetainUntil(fye, 10));
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<int> ReleaseAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Target t)
    {
        await using var cmd = new NpgsqlCommand(
            $"""
            UPDATE public."{t.ParentTable}"
               SET "Status" = 3, "CbteNro" = NULL
             WHERE "Id" = @id;
            """, conn, tx);
        cmd.Parameters.AddWithValue("id", t.ParentId);
        return await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<string> ScalarTextAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task BindStoreAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid storeId)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT set_config('app.store_id', @storeId, true);", conn, tx);
        cmd.Parameters.AddWithValue("storeId", storeId.ToString("D"));
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<(NpgsqlConnection Conn, string Login)> OpenAppAsync()
    {
        var login = "app_1187_" + Guid.NewGuid().ToString("N")[..8];
        const string password = "app-1187-forge";
        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();
            await using var create = new NpgsqlCommand(
                $"CREATE ROLE {login} LOGIN PASSWORD '{password}' IN ROLE arggon_app;", owner);
            await create.ExecuteNonQueryAsync();
        }

        var builder = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString)
        {
            Username = login,
            Password = password,
            Pooling = false,
        };
        var app = new NpgsqlConnection(builder.ConnectionString);
        await app.OpenAsync();
        return (app, login);
    }

    /// <summary>Seeds an Unknown+consulted invoice (N = invN) and an Unknown+consulted CN (N = cnN).</summary>
    private async Task<(Guid StoreId, Guid InvoiceId, Guid CreditNoteId)> SeedAsync(long invN, long authN, long cnN)
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "F1187", "Addr", null, null, null, null, null, null, $"f1187-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"f1187-{storeId:N}"[..20],
            cuit: "20808080801",
            legalName: "F1187 Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: (int)(invN % 1000),
            automatedRecePointOfSale: (int)(invN % 1000) + 1,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-1187-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        var pos = (int)(invN % 1000);
        using (tenant.RunAs(storeId, "test-1187"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);

            var pay = $"pay-1187a-{storeId:N}"[..28];
            var charge = SubscriptionCharge.CreateApproved(storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 100m, pay, now);
            ctx.SubscriptionCharges.Add(charge);
            var hook = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay, 100m, now);
            ctx.SubscriptionInvoiceHooks.Add(hook);
            await ctx.SaveChangesAsync();
            var inv = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge.Id, hook.Id, pay, issuer.Id, "Homologacion",
                "80", "20808080801", "F1187 SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, pos, invN, now);
            inv.MarkUnknown("timeout", now);
            inv.RecordFeCompConsultar("<not-found/>", now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();

            var pay2 = $"pay-1187b-{storeId:N}"[..28];
            var charge2 = SubscriptionCharge.CreateApproved(storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 80m, pay2, now);
            ctx.SubscriptionCharges.Add(charge2);
            var hook2 = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay2, 80m, now);
            ctx.SubscriptionInvoiceHooks.Add(hook2);
            await ctx.SaveChangesAsync();
            var authInv = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge2.Id, hook2.Id, pay2, issuer.Id, "Homologacion",
                "80", "20808080801", "F1187 CN SA", "Monotributo", 80m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            authInv.AssignNumber(11, pos, authN, now);
            authInv.MarkAuthorized("CAE-1187", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now), null, null, now);
            ctx.PlatformSubscriptionInvoices.Add(authInv);
            await ctx.SaveChangesAsync();

            var nc = PlatformSubscriptionCreditNote.CreatePending(
                storeId, authInv.Id, issuer.Id, "Homologacion",
                PlatformSubscriptionCreditNoteReason.Refund, 80m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            nc.AssignNumber(13, pos, cnN, now);
            nc.MarkUnknown("timeout", now);
            nc.RecordFeCompConsultar("<not-found/>", now);
            ctx.PlatformSubscriptionCreditNotes.Add(nc);
            await ctx.SaveChangesAsync();

            return (storeId, inv.Id, nc.Id);
        }
    }
}
