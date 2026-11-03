using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>#974 schema: issuer + invoice + NC uniques, rejected-CbteNro path, grants.</summary>
public class PlatformSubscriptionInvoice974MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<PlatformSubscriptionInvoice974MigrationTests>>
{
    private readonly PostgreSqlDatabaseFixture<PlatformSubscriptionInvoice974MigrationTests> _fixture;

    public PlatformSubscriptionInvoice974MigrationTests(
        PostgreSqlDatabaseFixture<PlatformSubscriptionInvoice974MigrationTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task UpApplies_TablesIndexesAndPartialArcaUniques()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        foreach (var table in new[]
                 {
                     "PlatformFiscalIssuers",
                     "PlatformSubscriptionInvoices",
                     "PlatformSubscriptionCreditNotes",
                 })
        {
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = @t;""",
                conn);
            cmd.Parameters.AddWithValue("t", table);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        foreach (var index in new[]
                 {
                     "UQ_PlatformFiscalIssuers_Code",
                     "UQ_PlatformFiscalIssuers_ActivePerEnvironment",
                     "UQ_PlatformSubscriptionInvoices_AuthorizedPaymentId",
                     "UQ_PlatformSubscriptionInvoices_SubscriptionChargeId",
                     "UQ_PlatformSubscriptionInvoices_SubscriptionInvoiceHookId",
                     "UQ_PlatformSubscriptionInvoices_ArcaNumber",
                     "UQ_PlatformSubscriptionCreditNotes_ArcaNumber",
                     "UQ_PlatformSubscriptionCreditNotes_ExternalRefundId",
                     "IX_PlatformSubscriptionInvoices_LegalHold",
                     "IX_PlatformSubscriptionCreditNotes_LegalHold",
                 })
        {
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM pg_indexes WHERE indexname = @i;""",
                conn);
            cmd.Parameters.AddWithValue("i", index);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT pg_get_expr(i.indpred, i.indrelid)
            FROM pg_index i
            JOIN pg_class c ON c.oid = i.indexrelid
            WHERE c.relname = 'UQ_PlatformSubscriptionInvoices_ArcaNumber';
            """,
            conn))
        {
            var pred = (string?)await cmd.ExecuteScalarAsync();
            Assert.Contains("CbteNro", pred!, StringComparison.Ordinal);
            Assert.Contains("IS NOT NULL", pred!, StringComparison.OrdinalIgnoreCase);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT data_type, numeric_precision, numeric_scale
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = 'PlatformSubscriptionInvoices' AND column_name = 'AmountArs';
            """,
            conn))
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("numeric", reader.GetString(0));
            Assert.Equal(18, reader.GetInt32(1));
            Assert.Equal(2, reader.GetInt32(2));
        }
    }

    [Fact]
    public async Task Model_InvoiceAndCreditNote_AreITenantScoped_IssuerIsNot()
    {
        await using var context = _fixture.CreateContext();
        Assert.True(typeof(ITenantScoped).IsAssignableFrom(typeof(PlatformSubscriptionInvoice)));
        Assert.True(typeof(ITenantScoped).IsAssignableFrom(typeof(PlatformSubscriptionCreditNote)));
        Assert.False(typeof(ITenantScoped).IsAssignableFrom(typeof(PlatformFiscalIssuer)));

        var inv = context.Model.FindEntityType(typeof(PlatformSubscriptionInvoice));
        Assert.NotNull(inv);
        Assert.True(inv!.GetDeclaredQueryFilters().Any());
        var nc = context.Model.FindEntityType(typeof(PlatformSubscriptionCreditNote));
        Assert.NotNull(nc);
        Assert.True(nc!.GetDeclaredQueryFilters().Any());
        var issuer = context.Model.FindEntityType(typeof(PlatformFiscalIssuer));
        Assert.NotNull(issuer);
        Assert.False(issuer!.GetDeclaredQueryFilters().Any());
    }

    [Fact]
    public async Task RejectedInvoice_NullsCbteNro_AllowsReuseOfSameArcaNumber()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var payA = $"pay-a-{storeId:N}"[..28];
        var payB = $"pay-b-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Inv974", "Addr", null, null, null, null, null, null, $"i974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);

        var issuer = PlatformFiscalIssuer.Create(
            code: $"issuer-{storeId:N}"[..20],
            cuit: "20111111112",
            legalName: "Test Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 1,
            automatedRecePointOfSale: 2,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        // Issuer is not tenant-scoped — insert under platform.
        using (tenant.RunAsPlatform("test-974-issuer-seed"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid subId;
        Guid chargeAId;
        Guid chargeBId;
        Guid hookAId;
        Guid hookBId;
        using (tenant.RunAs(storeId, "test-974-invoice-seed"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            subId = sub.Id;
            ctx.StoreSubscriptions.Add(sub);

            var chargeA = SubscriptionCharge.CreateApproved(
                storeId, subId, SubscriptionPlan.SeedIds.B0, 19999.00m, payA, now);
            var chargeB = SubscriptionCharge.CreateApproved(
                storeId, subId, SubscriptionPlan.SeedIds.B0, 19999.00m, payB, now);
            chargeAId = chargeA.Id;
            chargeBId = chargeB.Id;
            ctx.SubscriptionCharges.Add(chargeA);
            ctx.SubscriptionCharges.Add(chargeB);

            var hookA = SubscriptionInvoiceHook.CreatePending(storeId, subId, payA, 19999.00m, now);
            var hookB = SubscriptionInvoiceHook.CreatePending(storeId, subId, payB, 19999.00m, now);
            hookAId = hookA.Id;
            hookBId = hookB.Id;
            ctx.SubscriptionInvoiceHooks.Add(hookA);
            ctx.SubscriptionInvoiceHooks.Add(hookB);
            await ctx.SaveChangesAsync();

            var invA = PlatformSubscriptionInvoice.CreatePending(
                storeId, subId, chargeAId, hookAId, payA, issuer.Id, "Homologacion",
                "80", "20111111112", "Receiver SA", "Monotributo", 19999.00m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            invA.AssignNumber(11, 1, 1001, now);
            ctx.PlatformSubscriptionInvoices.Add(invA);
            await ctx.SaveChangesAsync();

            // Reject A and release number.
            invA.MarkRejected("R", "rejected-for-test", now);
            await ctx.SaveChangesAsync();
            Assert.Null(invA.CbteNro);
            Assert.Equal(PlatformSubscriptionInvoiceStatus.Rejected, invA.Status);

            // B can take the same ARCA number without unique collision.
            var invB = PlatformSubscriptionInvoice.CreatePending(
                storeId, subId, chargeBId, hookBId, payB, issuer.Id, "Homologacion",
                "80", "20111111112", "Receiver SA", "Monotributo", 19999.00m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            invB.AssignNumber(11, 1, 1001, now);
            ctx.PlatformSubscriptionInvoices.Add(invB);
            await ctx.SaveChangesAsync();
            Assert.Equal(1001L, invB.CbteNro);
        }
    }

    [Fact]
    public async Task AuthorizedPaymentId_IsUnique()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-u-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Uniq974", "Addr", null, null, null, null, null, null, $"u974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);

        var issuer = PlatformFiscalIssuer.Create(
            code: $"uniq-{storeId:N}"[..20],
            cuit: "20222222223",
            legalName: "Uniq Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 3,
            automatedRecePointOfSale: 4,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-uniq-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        using (tenant.RunAs(storeId, "test-974-uniq-invoice"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);
            var charge1 = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 100m, pay + "1", now);
            var charge2 = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 100m, pay + "2", now);
            ctx.SubscriptionCharges.AddRange(charge1, charge2);
            var hook1 = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay + "1", 100m, now);
            var hook2 = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay + "2", 100m, now);
            ctx.SubscriptionInvoiceHooks.AddRange(hook1, hook2);
            await ctx.SaveChangesAsync();

            var inv1 = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge1.Id, hook1.Id, pay, issuer.Id, "Homologacion",
                "80", "20222222223", "R", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            ctx.PlatformSubscriptionInvoices.Add(inv1);
            await ctx.SaveChangesAsync();

            var inv2 = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge2.Id, hook2.Id, pay, issuer.Id, "Homologacion",
                "80", "20222222223", "R", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            ctx.PlatformSubscriptionInvoices.Add(inv2);
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.Contains("UQ_PlatformSubscriptionInvoices_AuthorizedPaymentId", ex.InnerException?.Message ?? ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task CreditNote_LinksOriginalInvoice_AndRejectReleasesNumber()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-n-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Nc974", "Addr", null, null, null, null, null, null, $"n974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);

        var issuer = PlatformFiscalIssuer.Create(
            code: $"nc-{storeId:N}"[..20],
            cuit: "20333333334",
            legalName: "NC Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 5,
            automatedRecePointOfSale: 6,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-nc-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        using (tenant.RunAs(storeId, "test-974-nc"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);
            var charge = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 50m, pay, now);
            ctx.SubscriptionCharges.Add(charge);
            var hook = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay, 50m, now);
            ctx.SubscriptionInvoiceHooks.Add(hook);
            await ctx.SaveChangesAsync();

            var inv = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge.Id, hook.Id, pay, issuer.Id, "Homologacion",
                "80", "20333333334", "R", "Monotributo", 50m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 5, 2002, now);
            inv.MarkAuthorized("CAE123", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now), null, null, now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();

            var nc = PlatformSubscriptionCreditNote.CreatePending(
                storeId, inv.Id, issuer.Id, "Homologacion",
                PlatformSubscriptionCreditNoteReason.Refund, 50m,
                "ManualComprobantesEnLinea", fyEnd, retain, now,
                externalRefundId: $"ref-{storeId:N}"[..24]);
            nc.AssignNumber(13, 5, 3003, now);
            ctx.PlatformSubscriptionCreditNotes.Add(nc);
            await ctx.SaveChangesAsync();

            nc.MarkRejected("R", "nc-rejected", now);
            await ctx.SaveChangesAsync();
            Assert.Null(nc.CbteNro);

            var nc2 = PlatformSubscriptionCreditNote.CreatePending(
                storeId, inv.Id, issuer.Id, "Homologacion",
                PlatformSubscriptionCreditNoteReason.Chargeback, 25m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            nc2.AssignNumber(13, 5, 3003, now);
            ctx.PlatformSubscriptionCreditNotes.Add(nc2);
            await ctx.SaveChangesAsync();
            Assert.Equal(3003L, nc2.CbteNro);
        }
    }


    [Fact]
    public async Task HardenReview_XmlCreditedColumns_IssuerCheck_AndDefinerPresent()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        foreach (var (table, col) in new[]
                 {
                     ("PlatformSubscriptionInvoices", "ArcaRequestXml"),
                     ("PlatformSubscriptionInvoices", "ArcaResponseXml"),
                     ("PlatformSubscriptionInvoices", "CreditedAmountArs"),
                     ("PlatformSubscriptionCreditNotes", "ArcaRequestXml"),
                     ("PlatformSubscriptionCreditNotes", "ArcaResponseXml"),
                 })
        {
            await using var cmd = new NpgsqlCommand(
                """
                SELECT COUNT(*) FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = @t AND column_name = @c;
                """,
                conn);
            cmd.Parameters.AddWithValue("t", table);
            cmd.Parameters.AddWithValue("c", col);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_constraint
            WHERE conname = 'CK_PlatformFiscalIssuers_DistinctPointOfSale';
            """,
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.prosecdef
              AND p.proname IN (
                  'platform_subscription_invoice_mark_authorized',
                  'platform_subscription_credit_note_mark_authorized');
            """,
            conn))
        {
            Assert.Equal(2L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_trigger
            WHERE tgname IN (
                'trg_platform_subscription_invoice_freeze_authorized',
                'trg_platform_subscription_credit_note_freeze_authorized',
                'trg_platform_subscription_credit_note_recalc_credited')
              AND NOT tgisinternal;
            """,
            conn))
        {
            Assert.Equal(3L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task HardenReview_AuthorizedFreeze_BlocksAmountAndCaeTamper_AllowsLegalHold()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-f-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Frz974", "Addr", null, null, null, null, null, null, $"f974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"frz-{storeId:N}"[..20],
            cuit: "20444444445",
            legalName: "Freeze Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 7,
            automatedRecePointOfSale: 8,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-freeze-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-freeze"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);
            var charge = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 100m, pay, now);
            ctx.SubscriptionCharges.Add(charge);
            var hook = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay, 100m, now);
            ctx.SubscriptionInvoiceHooks.Add(hook);
            await ctx.SaveChangesAsync();

            var inv = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge.Id, hook.Id, pay, issuer.Id, "Homologacion",
                "80", "20444444445", "Freeze SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 7, 4004, now);
            inv.MarkAuthorized(
                "CAE-FREEZE", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now),
                "{}", "https://qr.example/freeze", now,
                arcaRequestXml: "<req/>", arcaResponseXml: "<res/>");
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;
            Assert.Equal("<res/>", inv.ArcaResponseXml);
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "AmountArs" = 0.01 WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("immutable", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "Cae" = 'TAMPERED' WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("immutable", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "CbteNro" = 1 WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("immutable", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "LegalHold" = TRUE, "UpdatedAt" = now() WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
    }

    [Fact]
    public async Task HardenReview_RemainingBalance_RejectsOverCredit_AndUpdatesCreditedAmountArs()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-b-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Bal974", "Addr", null, null, null, null, null, null, $"b974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"bal-{storeId:N}"[..20],
            cuit: "20555555556",
            legalName: "Balance Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 9,
            automatedRecePointOfSale: 10,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-bal-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-bal"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);
            var charge = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 100m, pay, now);
            ctx.SubscriptionCharges.Add(charge);
            var hook = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay, 100m, now);
            ctx.SubscriptionInvoiceHooks.Add(hook);
            await ctx.SaveChangesAsync();

            var inv = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge.Id, hook.Id, pay, issuer.Id, "Homologacion",
                "80", "20555555556", "Balance SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 9, 5005, now);
            inv.MarkAuthorized(
                "CAE-BAL", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now),
                null, null, now, arcaResponseXml: "<ok/>");
            inv.AssertCanIssueCredit(60m);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;

            var nc = PlatformSubscriptionCreditNote.CreatePending(
                storeId, inv.Id, issuer.Id, "Homologacion",
                PlatformSubscriptionCreditNoteReason.Refund, 60m,
                "ManualComprobantesEnLinea", fyEnd, retain, now,
                externalRefundId: $"ref-bal-{storeId:N}"[..24]);
            nc.AssignNumber(13, 9, 6006, now);
            nc.MarkAuthorized(
                "CAE-NC1", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now),
                null, null, now, arcaResponseXml: "<nc/>");
            ctx.PlatformSubscriptionCreditNotes.Add(nc);
            await ctx.SaveChangesAsync();

            inv.RecordCredit(60m, now);
            Assert.Equal(40m, inv.RemainingBalanceArs);
            var over = Assert.Throws<DomainValidationException>(() => inv.AssertCanIssueCredit(50m));
            Assert.Contains("exceeds remaining", over.Message, StringComparison.OrdinalIgnoreCase);
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """SELECT "CreditedAmountArs" FROM "PlatformSubscriptionInvoices" WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            Assert.Equal(60m, (decimal)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO "PlatformSubscriptionCreditNotes" (
                "Id", "StoreId", "OriginalInvoiceId", "IssuerId", "Environment",
                "AmountArs", "Currency", "Status", "Reason", "IssuingMode",
                "CreatedAt", "UpdatedAt", "LegalHold", "FiscalYearEnd", "RetainUntil", "ExternalRefundId")
            SELECT
                gen_random_uuid(), i."StoreId", i."Id", i."IssuerId", i."Environment",
                50.00, 'ARS', 0, 0, i."IssuingMode",
                now(), now(), false, i."FiscalYearEnd", i."RetainUntil", 'ref-bal-over'
            FROM "PlatformSubscriptionInvoices" i WHERE i."Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("exceeds", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
    }


    [Fact]
    public async Task DownThenUp_ReappliesSchema()
    {
        await using var context = _fixture.CreateContext();
        await context.Database.MigrateAsync("20261103190000_ValidatePaymentTransactionStoreId1036");
        await using (var check = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await check.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'PlatformSubscriptionInvoices';""",
                check);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await context.Database.MigrateAsync();
        await using (var check = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await check.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'PlatformSubscriptionInvoices';""",
                check);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }
}
