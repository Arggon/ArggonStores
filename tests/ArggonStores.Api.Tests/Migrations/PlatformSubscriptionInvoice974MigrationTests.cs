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
[RequiresUnmigratedDatabase]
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
                     "PlatformSubscriptionInvoiceAttempts",
                     "PlatformSubscriptionCreditNoteAttempts",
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
                     "UQ_PlatformSubInv_OneUnknownPerPos",
                     "UQ_PlatformSubCN_OneUnknownPerPos",
                     "IX_PlatformSubscriptionInvoiceAttempts_InvoiceId_StoreId",
                     "IX_PlatformSubscriptionInvoiceAttempts_StoreId",
                     "UQ_PlatformSubInvAtt_Invoice_AttemptKey",
                     "IX_PlatformSubscriptionInvoiceAttempts_StoreId_RetainUntil",
                     "AK_PlatformSubscriptionInvoices_Id_StoreId",
                     "AK_PlatformSubscriptionCreditNotes_Id_StoreId",
                     "IX_PlatformSubscriptionCreditNoteAttempts_CreditNoteId_StoreId",
                     "IX_PlatformSubscriptionCreditNoteAttempts_StoreId",
                     "UQ_PlatformSubCnAtt_CreditNote_AttemptKey",
                     "IX_PlatformSubscriptionCreditNoteAttempts_StoreId_RetainUntil",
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

            // Reject A and release number (Architect M6 / L-b: same-txn attempt audit).
            invA.MarkRejected("R", "rejected-for-test", now);
            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, invA.Id, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(1001, "issue", 1), 1001,
                PlatformSubscriptionInvoiceAttemptOutcome.RejectedClearR,
                PlatformSubscriptionInvoiceAttemptReason.ClearRejectedR,
                fyEnd, retain, now));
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
            ctx.PlatformSubscriptionCreditNoteAttempts.Add(PlatformSubscriptionCreditNoteAttempt.Create(
                storeId, nc.Id, PlatformSubscriptionCreditNoteAttempt.BuildAttemptKey(3003, "issue", 1), 3003,
                PlatformSubscriptionInvoiceAttemptOutcome.RejectedClearR,
                PlatformSubscriptionInvoiceAttemptReason.ClearRejectedR,
                fyEnd, retain, now));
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
            Assert.Equal("<res />", inv.ArcaResponseXml); // XmlDocument.OuterXml spacing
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
    public async Task Unknown974_ChecksAndConsultColumns_Present()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        foreach (var (table, col) in new[]
                 {
                     ("PlatformSubscriptionInvoices", "LastConsultedAt"),
                     ("PlatformSubscriptionInvoices", "LastConsultResponseXml"),
                     ("PlatformSubscriptionCreditNotes", "LastConsultedAt"),
                     ("PlatformSubscriptionCreditNotes", "LastConsultResponseXml"),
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

        foreach (var name in new[]
                 {
                     "CK_PlatformSubInv_UnknownRequiresCbteNro",
                     "CK_PlatformSubInv_NumberedRequireCbteNro",
                     "CK_PlatformSubInv_LastConsultXmlMax",
                     "CK_PlatformSubInv_ArcaRequestXmlMax",
                     "CK_PlatformSubInv_ArcaResponseXmlMax",
                     "CK_PlatformSubCN_UnknownRequiresCbteNro",
                     "CK_PlatformSubCN_NumberedRequireCbteNro",
                     "CK_PlatformSubCN_LastConsultXmlMax",
                     "CK_PlatformSubCN_ArcaRequestXmlMax",
                     "CK_PlatformSubCN_ArcaResponseXmlMax",
                 })
        {
            await using var cmd = new NpgsqlCommand(
                """SELECT COUNT(*) FROM pg_constraint WHERE conname = @n;""",
                conn);
            cmd.Parameters.AddWithValue("n", name);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task Unknown974_CheckRejectsUnknownWithoutCbteNro()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-uk-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Unk974", "Addr", null, null, null, null, null, null, $"uk974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"uk-{storeId:N}"[..20],
            cuit: "20666666667",
            legalName: "Unknown Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 11,
            automatedRecePointOfSale: 12,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-unknown-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-unknown-seed"))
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
                "80", "20666666667", "Unknown SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 11, 7007, now);
            inv.MarkUnknown("timeout", now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;
            Assert.Equal(7007L, inv.CbteNro);
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        // Unknown freeze blocks nulling CbteNro (L1); CHECK also forbids Unknown without number on INSERT.
        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "CbteNro" = NULL WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Equal("27000", ex.SqlState);
        }

        // Unknown row may update consult audit + UpdatedAt (L1 allow-list).
        await using (var cmd = new NpgsqlCommand(
            """
            UPDATE "PlatformSubscriptionInvoices"
               SET "LastConsultedAt" = now(),
                   "LastConsultResponseXml" = '<consultar/>',
                   "UpdatedAt" = now()
             WHERE "Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        // Observations frozen while staying Unknown.
        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "Observations" = 'nope' WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Equal("27000", ex.SqlState);
        }

        // AmountArs / CbteNro frozen on Unknown.
        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "AmountArs" = 1 WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Equal("27000", ex.SqlState);
        }
    }

    [Fact]
    public async Task Unknown974_Authorized_FreezesConsultColumns()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-ac-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "AuthConsult974", "Addr", null, null, null, null, null, null, $"ac974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"ac-{storeId:N}"[..20],
            cuit: "20919191919",
            legalName: "Auth Consult Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 11,
            automatedRecePointOfSale: 12,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-auth-consult-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-auth-consult-seed"))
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
                "80", "20919191919", "Auth Consult SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 11, 8118, now);
            inv.MarkUnknown("timeout", now);
            inv.RecordFeCompConsultar("<consultar-auth/>", now);
            // Authorize via DEFINER path in SQL below; seed as Requesting→ will use mark_authorized
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT public.platform_subscription_invoice_mark_authorized(
                @id, 'CAE-AC', CURRENT_DATE, CURRENT_DATE,
                '{}', 'https://qr.example/ac', null, null, null, null, null);
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand(
            """
            UPDATE "PlatformSubscriptionInvoices"
               SET "LastConsultedAt" = now(),
                   "LastConsultResponseXml" = '<tamper/>',
                   "UpdatedAt" = now()
             WHERE "Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Equal("27000", ex.SqlState);
        }
    }

    [Fact]
    public async Task Unknown974_M1_NeverReceived_ReleasesAndReissuesSameN()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var payA = $"pay-ri-{storeId:N}"[..28];
        var payB = $"pay-rj-{storeId:N}"[..28];
        const long n = 8008L;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Reissue974", "Addr", null, null, null, null, null, null, $"ri974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"ri-{storeId:N}"[..20],
            cuit: "20777777778",
            legalName: "Reissue Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 13,
            automatedRecePointOfSale: 14,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-reissue-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        using (tenant.RunAs(storeId, "test-974-reissue"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);
            var chargeA = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 100m, payA, now);
            var chargeB = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 100m, payB, now);
            ctx.SubscriptionCharges.AddRange(chargeA, chargeB);
            var hookA = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, payA, 100m, now);
            var hookB = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, payB, 100m, now);
            ctx.SubscriptionInvoiceHooks.AddRange(hookA, hookB);
            await ctx.SaveChangesAsync();

            var invA = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, chargeA.Id, hookA.Id, payA, issuer.Id, "Homologacion",
                "80", "20777777778", "Reissue SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            invA.AssignNumber(11, 13, n, now);
            invA.MarkUnknown("timeout", now);
            invA.RecordFeCompConsultar("<not-found/>", now);
            invA.MarkRejected("never-received", "arca never saw it", now);
            ctx.PlatformSubscriptionInvoices.Add(invA);
            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, invA.Id, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(n, "consult", 1), n,
                PlatformSubscriptionInvoiceAttemptOutcome.NeverReceivedReleased,
                PlatformSubscriptionInvoiceAttemptReason.NeverReceived,
                fyEnd, retain, now, consultResponseXml: "<not-found/>"));
            await ctx.SaveChangesAsync();
            Assert.Null(invA.CbteNro);
            Assert.Equal(PlatformSubscriptionInvoiceStatus.Rejected, invA.Status);

            var invB = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, chargeB.Id, hookB.Id, payB, issuer.Id, "Homologacion",
                "80", "20777777778", "Reissue SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            invB.AssignNumber(11, 13, n, now);
            ctx.PlatformSubscriptionInvoices.Add(invB);
            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, invB.Id, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(n, "issue", 1), n,
                PlatformSubscriptionInvoiceAttemptOutcome.EnteredUnknown,
                PlatformSubscriptionInvoiceAttemptReason.WsfeTimeout,
                fyEnd, retain, now));
            await ctx.SaveChangesAsync();
            Assert.Equal(n, invB.CbteNro);
            Assert.Equal(PlatformSubscriptionInvoiceStatus.Requesting, invB.Status);
        }
    }

    [Fact]
    public async Task Unknown974_M1_AdoptCae_ViaMarkAuthorized_NoReissue()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-ad-{storeId:N}"[..28];
        const long n = 8119L;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Adopt974", "Addr", null, null, null, null, null, null, $"ad974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"ad-{storeId:N}"[..20],
            cuit: "20888888889",
            legalName: "Adopt Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 15,
            automatedRecePointOfSale: 16,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-adopt-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-adopt"))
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
                "80", "20888888889", "Adopt SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 15, n, now);
            inv.MarkUnknown("timeout", now);
            inv.RecordFeCompConsultar("<consultar-autorizado/>", now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT public.platform_subscription_invoice_mark_authorized(
                @id, 'CAE-ADOPT', CURRENT_DATE, CURRENT_DATE,
                '{}', 'https://qr.example/adopt', null, null, null, null, null);
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT "Status", "CbteNro", "Cae"
              FROM "PlatformSubscriptionInvoices"
             WHERE "Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal((int)PlatformSubscriptionInvoiceStatus.Authorized, reader.GetInt32(0));
            Assert.Equal(n, reader.GetInt64(1));
            Assert.Equal("CAE-ADOPT", reader.GetString(2));
        }

        await using var assertCtx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "test-974-adopt-assert"))
        {
            assertCtx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, invoiceId, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(n, "consult", 1), n,
                PlatformSubscriptionInvoiceAttemptOutcome.AuthorizedAdopted,
                PlatformSubscriptionInvoiceAttemptReason.AuthorizedAdopted,
                fyEnd, retain, now, consultResponseXml: "<consultar-autorizado/>"));
            await assertCtx.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Unknown974_M1_ConsultFailure_BlocksIssuingOnSamePos()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var payA = $"pay-bl-{storeId:N}"[..28];
        var payB = $"pay-bm-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Block974", "Addr", null, null, null, null, null, null, $"bl974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"bl-{storeId:N}"[..20],
            cuit: "20666666667",
            legalName: "Block Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 17,
            automatedRecePointOfSale: 18,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-block-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        using (tenant.RunAs(storeId, "test-974-block"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);
            var chargeA = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 100m, payA, now);
            var chargeB = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 100m, payB, now);
            ctx.SubscriptionCharges.AddRange(chargeA, chargeB);
            var hookA = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, payA, 100m, now);
            var hookB = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, payB, 100m, now);
            ctx.SubscriptionInvoiceHooks.AddRange(hookA, hookB);
            await ctx.SaveChangesAsync();

            var unknown = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, chargeA.Id, hookA.Id, payA, issuer.Id, "Homologacion",
                "80", "20666666667", "Block SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            unknown.AssignNumber(11, 17, 9001, now);
            unknown.MarkUnknown("timeout", now);
            ctx.PlatformSubscriptionInvoices.Add(unknown);
            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, unknown.Id, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(9001, "consult", 1), 9001,
                PlatformSubscriptionInvoiceAttemptOutcome.ConsultFailed,
                PlatformSubscriptionInvoiceAttemptReason.ConsultFailed,
                fyEnd, retain, now));
            await ctx.SaveChangesAsync();

            var next = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, chargeB.Id, hookB.Id, payB, issuer.Id, "Homologacion",
                "80", "20666666667", "Block SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            next.AssignNumber(11, 17, 9002, now);
            ctx.PlatformSubscriptionInvoices.Add(next);
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            var msg = ex.InnerException?.Message ?? ex.Message;
            Assert.Contains("Unknown", msg, StringComparison.OrdinalIgnoreCase);
        }
    }


    [Fact]
    public async Task Unknown974_Architect_AttemptKeyUnique_OnConflictFriendly()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-ak-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Ak974", "Addr", null, null, null, null, null, null, $"ak974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"ak-{storeId:N}"[..20],
            cuit: "20999999991",
            legalName: "Ak Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 21,
            automatedRecePointOfSale: 22,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-ak-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-ak"))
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
                "80", "20999999991", "Ak SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 21, 7001, now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;

            var key = PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(7001, "issue", 1);
            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, invoiceId, key, 7001,
                PlatformSubscriptionInvoiceAttemptOutcome.EnteredUnknown,
                PlatformSubscriptionInvoiceAttemptReason.WsfeTimeout,
                fyEnd, retain, now));
            await ctx.SaveChangesAsync();

            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, invoiceId, key, 7001,
                PlatformSubscriptionInvoiceAttemptOutcome.EnteredUnknown,
                PlatformSubscriptionInvoiceAttemptReason.WsfeTimeout,
                fyEnd, retain, now, id: Guid.NewGuid()));
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.Contains("UQ_PlatformSubInvAtt_Invoice_AttemptKey", (ex.InnerException?.Message ?? ex.Message), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Unknown974_Architect_ReleaseFromUnknown_RequiresAttemptAuditRow()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-ra-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Ra974", "Addr", null, null, null, null, null, null, $"ra974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"ra-{storeId:N}"[..20],
            cuit: "20989898981",
            legalName: "Ra Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 23,
            automatedRecePointOfSale: 24,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-ra-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-ra"))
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
                "80", "20989898981", "Ra SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 23, 7101, now);
            inv.MarkUnknown("timeout", now);
            inv.RecordFeCompConsultar("<not-found/>", now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;

            // Without attempt audit row, releasing CbteNro from Unknown must fail.
            inv.MarkRejected("never-received", "arca never saw it", now);
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.Contains("attempt", (ex.InnerException?.Message ?? ex.Message), StringComparison.OrdinalIgnoreCase);

            // Reload Unknown row; attempt + release must be same SaveChanges (xmin = txid_current).
            ctx.ChangeTracker.Clear();
            using (tenant.RunAs(storeId, "test-974-ra-retry"))
            {
                var reloaded = await ctx.PlatformSubscriptionInvoices.SingleAsync(i => i.Id == invoiceId);
                Assert.Equal(PlatformSubscriptionInvoiceStatus.Unknown, reloaded.Status);
                Assert.Equal(7101L, reloaded.CbteNro);

                reloaded.MarkRejected("never-received", "arca never saw it", now);
                ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                    storeId, invoiceId, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(7101, "consult", 1), 7101,
                    PlatformSubscriptionInvoiceAttemptOutcome.NeverReceivedReleased,
                    PlatformSubscriptionInvoiceAttemptReason.NeverReceived,
                    fyEnd, retain, now, consultResponseXml: "<not-found/>"));
                await ctx.SaveChangesAsync();
                Assert.Null(reloaded.CbteNro);
            }
        }
    }

    [Fact]
    public async Task Unknown974_Reviewer_UnknownFreeze_BlocksAmountChange()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-fz-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Fz974", "Addr", null, null, null, null, null, null, $"fz974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"fz-{storeId:N}"[..20],
            cuit: "20878787871",
            legalName: "Fz Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 25,
            automatedRecePointOfSale: 26,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-fz-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-fz"))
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
                "80", "20878787871", "Fz SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 25, 7201, now);
            inv.MarkUnknown("timeout", now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "AmountArs" = 999 WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Contains("immutable", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Unknown974_Legal_AttemptsExcludedFromPurgeList_AndPurgeFunctionExists()
    {
        Assert.True(ArggonStores.Domain.Legal.OperationalPurgeExclusions.IsExcluded("PlatformSubscriptionInvoiceAttempts"));
        Assert.True(ArggonStores.Domain.Legal.OperationalPurgeExclusions.IsExcluded("PlatformSubscriptionCreditNoteAttempts"));
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        foreach (var fn in new[]
                 {
                     "platform_subscription_invoice_attempts_purge_expired",
                     "platform_subscription_credit_note_attempts_purge_expired",
                 })
        {
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT pg_get_function_identity_arguments(p.oid)
                FROM pg_proc p
                JOIN pg_namespace n ON n.oid = p.pronamespace
                WHERE n.nspname = 'public' AND p.proname = @fn;
                """,
                conn))
            {
                cmd.Parameters.AddWithValue("fn", fn);
                var args = (string)(await cmd.ExecuteScalarAsync())!;
                Assert.Contains("uuid", args, StringComparison.Ordinal);
                Assert.Contains("date", args, StringComparison.Ordinal);
                Assert.Contains("integer", args, StringComparison.Ordinal);
                Assert.Contains("p_store_id", args, StringComparison.Ordinal);
            }
        }
    }


    [Fact]
    public async Task Unknown974_M1_AttemptTable_AppendOnlyGrants()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT has_table_privilege('arggon_app', 'public."PlatformSubscriptionInvoiceAttempts"', 'SELECT')
               AND has_table_privilege('arggon_app', 'public."PlatformSubscriptionInvoiceAttempts"', 'INSERT')
               AND NOT has_table_privilege('arggon_app', 'public."PlatformSubscriptionInvoiceAttempts"', 'UPDATE')
               AND NOT has_table_privilege('arggon_app', 'public."PlatformSubscriptionInvoiceAttempts"', 'DELETE')
               AND NOT has_table_privilege('arggon_app', 'public."PlatformSubscriptionInvoiceAttempts"', 'TRUNCATE');
            """,
            conn))
        {
            Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task Unknown974_Architect_M6_RequestingReject_RequiresSameTxnAttempt()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-rq-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Rq974", "Addr", null, null, null, null, null, null, $"rq974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"rq-{storeId:N}"[..20],
            cuit: "20121212123",
            legalName: "Rq Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 31,
            automatedRecePointOfSale: 32,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-rq-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        using (tenant.RunAs(storeId, "test-974-rq"))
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
                "80", "20121212123", "Rq SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 31, 9101, now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();

            inv.MarkRejected("R", "clear-r", now);
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.Contains("attempt", (ex.InnerException?.Message ?? ex.Message), StringComparison.OrdinalIgnoreCase);

            inv.MarkRejected("R", "clear-r", now); // still Rejected in memory
            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, inv.Id, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(9101, "issue", 1), 9101,
                PlatformSubscriptionInvoiceAttemptOutcome.RejectedClearR,
                PlatformSubscriptionInvoiceAttemptReason.ClearRejectedR,
                fyEnd, retain, now));
            await ctx.SaveChangesAsync();
            Assert.Null(inv.CbteNro);
            Assert.Equal(PlatformSubscriptionInvoiceStatus.Rejected, inv.Status);
        }
    }

    [Fact]
    public async Task Unknown974_Reviewer_Lb_ReleaseAttempt_MustMatchReleasedN()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-lb-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Lb974", "Addr", null, null, null, null, null, null, $"lb974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"lb-{storeId:N}"[..20],
            cuit: "20343434345",
            legalName: "Lb Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 33,
            automatedRecePointOfSale: 34,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-lb-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        using (tenant.RunAs(storeId, "test-974-lb"))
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
                "80", "20343434345", "Lb SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 33, 9202, now);
            inv.MarkUnknown("timeout", now);
            inv.RecordFeCompConsultar("<not-found/>", now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();

            // Wrong AttemptedCbteNro must not satisfy the release trigger.
            inv.MarkRejected("never-received", "mismatch", now);
            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, inv.Id, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(9999, "consult", 1), 9999,
                PlatformSubscriptionInvoiceAttemptOutcome.NeverReceivedReleased,
                PlatformSubscriptionInvoiceAttemptReason.NeverReceived,
                fyEnd, retain, now, consultResponseXml: "<not-found/>"));
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.Contains("attempt", (ex.InnerException?.Message ?? ex.Message), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Unknown974_Architect_M6c_CreditNoteRelease_RequiresSameTxnAttempt()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-cn-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "CnRel974", "Addr", null, null, null, null, null, null, $"cnr974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"cnr-{storeId:N}"[..20],
            cuit: "20454545456",
            legalName: "CnRel Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 35,
            automatedRecePointOfSale: 36,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-cnr-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        using (tenant.RunAs(storeId, "test-974-cnr"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);
            var charge = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 80m, pay, now);
            ctx.SubscriptionCharges.Add(charge);
            var hook = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay, 80m, now);
            ctx.SubscriptionInvoiceHooks.Add(hook);
            await ctx.SaveChangesAsync();

            var inv = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge.Id, hook.Id, pay, issuer.Id, "Homologacion",
                "80", "20454545456", "CnRel SA", "Monotributo", 80m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 35, 9303, now);
            inv.MarkAuthorized("CAE-CNR", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now), null, null, now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();

            var nc = PlatformSubscriptionCreditNote.CreatePending(
                storeId, inv.Id, issuer.Id, "Homologacion",
                PlatformSubscriptionCreditNoteReason.Refund, 80m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            nc.AssignNumber(13, 35, 9404, now);
            nc.MarkUnknown("timeout", now);
            nc.RecordFeCompConsultar("<not-found/>", now);
            ctx.PlatformSubscriptionCreditNotes.Add(nc);
            await ctx.SaveChangesAsync();

            nc.MarkRejected("never-received", "cn never", now);
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.Contains("attempt", (ex.InnerException?.Message ?? ex.Message), StringComparison.OrdinalIgnoreCase);

            nc.MarkRejected("never-received", "cn never", now);
            ctx.PlatformSubscriptionCreditNoteAttempts.Add(PlatformSubscriptionCreditNoteAttempt.Create(
                storeId, nc.Id, PlatformSubscriptionCreditNoteAttempt.BuildAttemptKey(9404, "consult", 1), 9404,
                PlatformSubscriptionInvoiceAttemptOutcome.NeverReceivedReleased,
                PlatformSubscriptionInvoiceAttemptReason.NeverReceived,
                fyEnd, retain, now, consultResponseXml: "<not-found/>"));
            await ctx.SaveChangesAsync();
            Assert.Null(nc.CbteNro);
            Assert.Equal(PlatformSubscriptionInvoiceStatus.Rejected, nc.Status);
        }
    }

    [Fact]
    public async Task Unknown974_Architect_M5_PurgeExpired_RejectsNullStoreId()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """SELECT public.platform_subscription_invoice_attempts_purge_expired(NULL, CURRENT_DATE, 10);""",
            conn);
        var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteScalarAsync());
        Assert.Equal("22004", ex.SqlState);
        Assert.Contains("p_store_id", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AttemptTables_BlockUpdateAndTruncate_AppendOnly()
    {
        // Security / Data L2 at c49328a8: BEFORE UPDATE (+ TRUNCATE) raise like RetentionEvents.
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        foreach (var table in new[]
                 {
                     "PlatformSubscriptionInvoiceAttempts",
                     "PlatformSubscriptionCreditNoteAttempts"
                 })
        {
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT COUNT(*) FROM pg_trigger tg
                JOIN pg_proc p ON p.oid = tg.tgfoid
                WHERE tg.tgrelid = @reg::regclass
                  AND NOT tg.tgisinternal
                  AND tg.tgenabled IN ('O', 'A')
                  AND p.proname = 'platform_subscription_attempt_block_update';
                """,
                conn))
            {
                cmd.Parameters.AddWithValue("reg", $"public.\"{table}\"");
                Assert.True((long)(await cmd.ExecuteScalarAsync())! >= 1L, table + " UPDATE guard");
            }

            await using (var cmd = new NpgsqlCommand($"""TRUNCATE public."{table}";""", conn))
            {
                var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
                Assert.Equal("42501", ex.SqlState);
                Assert.Contains("TRUNCATE", ex.MessageText, StringComparison.OrdinalIgnoreCase);
            }
        }

        // Seed under replica to skip FKs; UPDATE under origin must raise 42501 (append-only).
        var storeId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var fy = new DateOnly(DateTime.UtcNow.Year, 12, 31);
        var retain = fy.AddYears(10);
        Guid id;
        await using (var tx = await conn.BeginTransactionAsync())
        {
            await using (var role = new NpgsqlCommand(
                "SET LOCAL session_replication_role = 'replica';", conn, (NpgsqlTransaction)tx))
            {
                await role.ExecuteNonQueryAsync();
            }

            await using (var seed = new NpgsqlCommand(
                """
                INSERT INTO "PlatformSubscriptionInvoiceAttempts" (
                    "Id", "StoreId", "InvoiceId", "AttemptKey", "AttemptedCbteNro",
                    "Outcome", "ReasonCode", "FiscalYearEnd", "RetainUntil", "LegalHold", "CreatedAt")
                VALUES (
                    gen_random_uuid(), @store, @inv, @key, 1,
                    0, 0, @fy, @ret, false, now())
                RETURNING "Id";
                """,
                conn,
                (NpgsqlTransaction)tx))
            {
                seed.Parameters.AddWithValue("store", storeId);
                seed.Parameters.AddWithValue("inv", invoiceId);
                seed.Parameters.AddWithValue("key", $"upd-guard-{storeId:N}"[..40]);
                seed.Parameters.AddWithValue("fy", fy);
                seed.Parameters.AddWithValue("ret", retain);
                id = (Guid)(await seed.ExecuteScalarAsync())!;
            }

            await tx.CommitAsync();
        }

        await using (var upd = new NpgsqlCommand(
            """
            UPDATE public."PlatformSubscriptionInvoiceAttempts"
               SET "LegalHold" = "LegalHold"
             WHERE "Id" = @id;
            """,
            conn))
        {
            upd.Parameters.AddWithValue("id", id);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await upd.ExecuteNonQueryAsync());
            Assert.Equal("42501", ex.SqlState);
            Assert.Contains("append-only", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task PurgeExpired_RejectsAsOfAfterArtToday_InvoiceAndCreditNote()
    {
        // Security / Data L4: refuse p_as_of later than ART today.
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        var storeId = Guid.NewGuid();
        await using (var setGuc = new NpgsqlCommand(
            $"SELECT set_config('app.store_id', '{storeId}', false);", conn))
        {
            await setGuc.ExecuteNonQueryAsync();
        }

        foreach (var fn in new[]
                 {
                     "platform_subscription_invoice_attempts_purge_expired",
                     "platform_subscription_credit_note_attempts_purge_expired"
                 })
        {
            await using var cmd = new NpgsqlCommand(
                $"""
                SELECT public.{fn}(
                    @store,
                    ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date + 1),
                    10);
                """,
                conn);
            cmd.Parameters.AddWithValue("store", storeId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteScalarAsync());
            Assert.Equal("22023", ex.SqlState);
            Assert.Contains("ART today", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }
        await using (var resetGuc = new NpgsqlCommand("SELECT set_config('app.store_id', '', false);", conn))
        {
            await resetGuc.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task PurgeExpired_RejectsNullAsOf_InvoiceAndCreditNote()
    {
        // #1202 Security P3: NULL p_as_of → 22004 (same contract as p_store_id).
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        var storeId = Guid.NewGuid();
        await using (var setGuc = new NpgsqlCommand(
            $"SELECT set_config('app.store_id', '{storeId}', false);", conn))
        {
            await setGuc.ExecuteNonQueryAsync();
        }

        foreach (var fn in new[]
                 {
                     "platform_subscription_invoice_attempts_purge_expired",
                     "platform_subscription_credit_note_attempts_purge_expired"
                 })
        {
            await using var cmd = new NpgsqlCommand(
                $"""SELECT public.{fn}(@store, NULL::date, 10);""",
                conn);
            cmd.Parameters.AddWithValue("store", storeId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteScalarAsync());
            Assert.Equal("22004", ex.SqlState);
            Assert.Contains("p_as_of", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }
        await using (var resetGuc = new NpgsqlCommand("SELECT set_config('app.store_id', '', false);", conn))
        {
            await resetGuc.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task PurgeExpired_AllowsAsOfEqualToArtToday_InvoiceAndCreditNote()
    {
        // #1202 Security P3: ART today is the inclusive ceiling (must not raise 22023).
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        var storeId = Guid.NewGuid();
        await using (var setGuc = new NpgsqlCommand(
            $"SELECT set_config('app.store_id', '{storeId}', false);", conn))
        {
            await setGuc.ExecuteNonQueryAsync();
        }

        foreach (var fn in new[]
                 {
                     "platform_subscription_invoice_attempts_purge_expired",
                     "platform_subscription_credit_note_attempts_purge_expired"
                 })
        {
            await using var cmd = new NpgsqlCommand(
                $"""
                SELECT public.{fn}(
                    @store,
                    (now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date,
                    10);
                """,
                conn);
            cmd.Parameters.AddWithValue("store", storeId);
            var result = await cmd.ExecuteScalarAsync();
            Assert.NotNull(result);
            Assert.True(Convert.ToInt64(result) >= 0L, fn + " returned negative");
        }
        await using (var resetGuc = new NpgsqlCommand("SELECT set_config('app.store_id', '', false);", conn))
        {
            await resetGuc.ExecuteNonQueryAsync();
        }
    }


    [Fact]
    public async Task Unknown974_ParallelCreditNotes_SerializeViaParentForUpdate()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-cx-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Conc974", "Addr", null, null, null, null, null, null, $"cx974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        Guid invoiceId;
        Guid issuerId;
        await using (var ctx = _fixture.CreateContext(tenant))
        {
            var issuer = PlatformFiscalIssuer.Create(
                code: $"cx-{storeId:N}"[..20],
                cuit: "20888888889",
                legalName: "Conc Issuer",
                ivaCondition: "Monotributo",
                defaultInvoiceLetter: "C",
                defaultCbteTipo: 11,
                defaultCreditNoteCbteTipo: 13,
                manualPointOfSale: 15,
                automatedRecePointOfSale: 16,
                environment: "Homologacion",
                issuingMode: "ManualComprobantesEnLinea",
                utcNow: now,
                isActive: false);
            using (tenant.RunAsPlatform("test-974-conc-issuer"))
            {
                ctx.PlatformFiscalIssuers.Add(issuer);
                await ctx.SaveChangesAsync();
            }

            issuerId = issuer.Id;
            using (tenant.RunAs(storeId, "test-974-conc"))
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
                    "80", "20888888889", "Conc SA", "Monotributo", 100m,
                    "ManualComprobantesEnLinea", fyEnd, retain, now);
                inv.AssignNumber(11, 15, 9009, now);
                inv.MarkAuthorized(
                    "CAE-CONC", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now),
                    null, null, now);
                ctx.PlatformSubscriptionInvoices.Add(inv);
                await ctx.SaveChangesAsync();
                invoiceId = inv.Id;
            }
        }

        async Task<Exception?> InsertNcAsync(decimal amount, string refundId)
        {
            try
            {
                await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
                await conn.OpenAsync();
                await using var tx = await conn.BeginTransactionAsync();
                // Hold the parent lock briefly so the sibling races the same FOR UPDATE path.
                await using (var lockCmd = new NpgsqlCommand(
                    """SELECT 1 FROM "PlatformSubscriptionInvoices" WHERE "Id" = @id FOR UPDATE;""",
                    conn))
                {
                    lockCmd.Transaction = tx;
                    lockCmd.Parameters.AddWithValue("id", invoiceId);
                    await lockCmd.ExecuteScalarAsync();
                }

                await using var cmd = new NpgsqlCommand(
                    """
                    INSERT INTO "PlatformSubscriptionCreditNotes" (
                        "Id", "StoreId", "OriginalInvoiceId", "IssuerId", "Environment",
                        "AmountArs", "Currency", "Status", "Reason", "IssuingMode",
                        "CreatedAt", "UpdatedAt", "LegalHold", "FiscalYearEnd", "RetainUntil", "ExternalRefundId")
                    VALUES (
                        @id, @store, @invoice, @issuer, 'Homologacion',
                        @amount, 'ARS', 0, 0, 'ManualComprobantesEnLinea',
                        now(), now(), false, @fy, @retain, @refund);
                    """,
                    conn);
                cmd.Transaction = tx;
                cmd.Parameters.AddWithValue("id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("store", storeId);
                cmd.Parameters.AddWithValue("invoice", invoiceId);
                cmd.Parameters.AddWithValue("issuer", issuerId);
                cmd.Parameters.AddWithValue("amount", amount);
                cmd.Parameters.AddWithValue("fy", fyEnd);
                cmd.Parameters.AddWithValue("retain", retain);
                cmd.Parameters.AddWithValue("refund", refundId);
                await cmd.ExecuteNonQueryAsync();
                await Task.Delay(50); // widen race window while holding lock from AFTER trigger's FOR UPDATE
                await tx.CommitAsync();
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        var t1 = InsertNcAsync(60m, $"ref-c1-{storeId:N}"[..24]);
        var t2 = InsertNcAsync(60m, $"ref-c2-{storeId:N}"[..24]);
        var results = await Task.WhenAll(t1, t2);

        var successes = results.Count(r => r is null);
        var failures = results.Where(r => r is not null).ToList();
        Assert.Equal(1, successes);
        Assert.Single(failures);
        var pg = Assert.IsType<PostgresException>(failures[0]);
        Assert.Contains("exceeds", pg.Message, StringComparison.OrdinalIgnoreCase);

        await using var check = new NpgsqlConnection(_fixture.ConnectionString);
        await check.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """SELECT "CreditedAmountArs" FROM "PlatformSubscriptionInvoices" WHERE "Id" = @id;""",
            check))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            Assert.Equal(60m, (decimal)(await cmd.ExecuteScalarAsync())!);
        }
    }


    [Fact]
    public async Task Unknown974_UnknownCreditNote_CountsTowardRemainingBalance()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-ukb-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "UnkBal974", "Addr", null, null, null, null, null, null, $"ukb974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"ukb-{storeId:N}"[..20],
            cuit: "20121212121",
            legalName: "Unk Bal Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 17,
            automatedRecePointOfSale: 18,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-ukb-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-ukb"))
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
                "80", "20121212121", "Unk Bal SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 17, 9119, now);
            inv.MarkAuthorized(
                "CAE-UKB", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now),
                null, null, now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;

            var nc = PlatformSubscriptionCreditNote.CreatePending(
                storeId, inv.Id, issuer.Id, "Homologacion",
                PlatformSubscriptionCreditNoteReason.Refund, 70m,
                "ManualComprobantesEnLinea", fyEnd, retain, now,
                externalRefundId: $"ref-ukb-{storeId:N}"[..24]);
            nc.AssignNumber(13, 17, 9120, now);
            nc.MarkUnknown("timeout", now);
            ctx.PlatformSubscriptionCreditNotes.Add(nc);
            await ctx.SaveChangesAsync();
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """SELECT "CreditedAmountArs" FROM "PlatformSubscriptionInvoices" WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            Assert.Equal(70m, (decimal)(await cmd.ExecuteScalarAsync())!);
        }

        // Unknown NC still reserves balance — over-credit must fail.
        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO "PlatformSubscriptionCreditNotes" (
                "Id", "StoreId", "OriginalInvoiceId", "IssuerId", "Environment",
                "AmountArs", "Currency", "Status", "Reason", "IssuingMode",
                "CreatedAt", "UpdatedAt", "LegalHold", "FiscalYearEnd", "RetainUntil", "ExternalRefundId")
            SELECT
                gen_random_uuid(), i."StoreId", i."Id", i."IssuerId", i."Environment",
                40.00, 'ARS', 0, 0, i."IssuingMode",
                now(), now(), false, i."FiscalYearEnd", i."RetainUntil", 'ref-ukb-over'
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

    [Fact]
    public async Task Unknown974_Architect_M6a_NonRejectedNullOut_Blocked_InvoiceAndCreditNote()
    {
        // Nulling CbteNro while Status stays Requesting (1) must fail even with a same-txn attempt.
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-m6a-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "M6a974", "Addr", null, null, null, null, null, null, $"m6a974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"m6a-{storeId:N}"[..20],
            cuit: "20909090901",
            legalName: "M6a Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 41,
            automatedRecePointOfSale: 42,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-m6a-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        Guid creditNoteId;
        using (tenant.RunAs(storeId, "test-974-m6a"))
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
                "80", "20909090901", "M6a SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 41, 6101, now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;

            inv.MarkAuthorized("CAE-M6A", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now), null, null, now);
            await ctx.SaveChangesAsync();

            var nc = PlatformSubscriptionCreditNote.CreatePending(
                storeId, inv.Id, issuer.Id, "Homologacion",
                PlatformSubscriptionCreditNoteReason.Refund, 50m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            nc.AssignNumber(13, 41, 6102, now);
            ctx.PlatformSubscriptionCreditNotes.Add(nc);
            await ctx.SaveChangesAsync();
            creditNoteId = nc.Id;
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        // Credit note still Requesting (Status=1, CbteNro=6102): null without Status=3 must fail.
        await using (var tx = await conn.BeginTransactionAsync())
        {
            await using (var ins = new NpgsqlCommand(
                """
                INSERT INTO "PlatformSubscriptionCreditNoteAttempts" (
                    "Id", "StoreId", "CreditNoteId", "AttemptKey", "AttemptedCbteNro",
                    "Outcome", "ReasonCode", "FiscalYearEnd", "RetainUntil", "LegalHold", "CreatedAt")
                VALUES (
                    gen_random_uuid(), @store, @cn, 'm6a-cn-1', 6102,
                    4, 4, @fy, @ret, false, now());
                """, conn, tx))
            {
                ins.Parameters.AddWithValue("store", storeId);
                ins.Parameters.AddWithValue("cn", creditNoteId);
                ins.Parameters.AddWithValue("fy", fyEnd);
                ins.Parameters.AddWithValue("ret", retain);
                await ins.ExecuteNonQueryAsync();
            }

            await using (var upd = new NpgsqlCommand(
                """
                UPDATE "PlatformSubscriptionCreditNotes"
                   SET "CbteNro" = NULL
                 WHERE "Id" = @id;
                """, conn, (NpgsqlTransaction)tx))
            {
                upd.Parameters.AddWithValue("id", creditNoteId);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => upd.ExecuteNonQueryAsync());
                // Freeze (27000) or release-audit (23514) both block null-out without Status=Rejected.
                Assert.True(ex.SqlState is "23514" or "27000", ex.SqlState);
            }

            await tx.RollbackAsync();
        }

        // Invoice Requesting path: create via domain then SQL-null without Status=3.
        using (tenant.RunAs(storeId, "test-974-m6a-inv"))
        {
            ctx.ChangeTracker.Clear();
            var pay2 = $"pay-m6ai-{storeId:N}"[..28];
            var charge2 = SubscriptionCharge.CreateApproved(
                storeId,
                (await ctx.StoreSubscriptions.SingleAsync(s => s.StoreId == storeId)).Id,
                SubscriptionPlan.SeedIds.B0, 10m, pay2, now);
            ctx.SubscriptionCharges.Add(charge2);
            var hook2 = SubscriptionInvoiceHook.CreatePending(
                storeId, charge2.StoreSubscriptionId, pay2, 10m, now);
            ctx.SubscriptionInvoiceHooks.Add(hook2);
            await ctx.SaveChangesAsync();
            var inv2 = PlatformSubscriptionInvoice.CreatePending(
                storeId, charge2.StoreSubscriptionId, charge2.Id, hook2.Id, pay2, issuer.Id, "Homologacion",
                "80", "20909090901", "M6a2 SA", "Monotributo", 10m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv2.AssignNumber(11, 41, 6103, now);
            ctx.PlatformSubscriptionInvoices.Add(inv2);
            await ctx.SaveChangesAsync();
            invoiceId = inv2.Id;
        }

        await using (var tx = await conn.BeginTransactionAsync())
        {
            await using (var ins = new NpgsqlCommand(
                """
                INSERT INTO "PlatformSubscriptionInvoiceAttempts" (
                    "Id", "StoreId", "InvoiceId", "AttemptKey", "AttemptedCbteNro",
                    "Outcome", "ReasonCode", "FiscalYearEnd", "RetainUntil", "LegalHold", "CreatedAt")
                VALUES (
                    gen_random_uuid(), @store, @inv, 'm6a-inv-1', 6103,
                    4, 4, @fy, @ret, false, now());
                """, conn, (NpgsqlTransaction)tx))
            {
                ins.Parameters.AddWithValue("store", storeId);
                ins.Parameters.AddWithValue("inv", invoiceId);
                ins.Parameters.AddWithValue("fy", fyEnd);
                ins.Parameters.AddWithValue("ret", retain);
                await ins.ExecuteNonQueryAsync();
            }

            await using (var upd = new NpgsqlCommand(
                """
                UPDATE "PlatformSubscriptionInvoices"
                   SET "CbteNro" = NULL
                 WHERE "Id" = @id;
                """, conn, (NpgsqlTransaction)tx))
            {
                upd.Parameters.AddWithValue("id", invoiceId);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => upd.ExecuteNonQueryAsync());
                Assert.True(ex.SqlState is "23514" or "27000", ex.SqlState);
            }

            await tx.RollbackAsync();
        }
    }

    [Fact]
    public async Task Unknown974_Architect_M6b_OlderAttemptRow_DoesNotSatisfyRelease_InvoiceAndCreditNote()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-m6b-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "M6b974", "Addr", null, null, null, null, null, null, $"m6b974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"m6b-{storeId:N}"[..20],
            cuit: "20808080801",
            legalName: "M6b Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 43,
            automatedRecePointOfSale: 44,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-m6b-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        Guid creditNoteId;
        using (tenant.RunAs(storeId, "test-974-m6b"))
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
                "80", "20808080801", "M6b SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 43, 6201, now);
            inv.MarkUnknown("timeout", now);
            inv.RecordFeCompConsultar("<not-found/>", now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;

            // Older matching attempt in a prior committed transaction.
            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, invoiceId, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(6201, "consult", 1), 6201,
                PlatformSubscriptionInvoiceAttemptOutcome.NeverReceivedReleased,
                PlatformSubscriptionInvoiceAttemptReason.NeverReceived,
                fyEnd, retain, now, consultResponseXml: "<not-found/>"));
            await ctx.SaveChangesAsync();
            // Leave invoice Unknown with a committed older attempt — release in a later txn must fail (M6b).
        }

        // Rebuild clean invoice+CN for CN M6b, and prove invoice older-row rejection via SQL.
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        // Invoice still Unknown with older attempt committed — release in new txn must fail.
        await using (var tx = await conn.BeginTransactionAsync())
        {
            await using (var upd = new NpgsqlCommand(
                """
                UPDATE "PlatformSubscriptionInvoices"
                   SET "Status" = 3, "CbteNro" = NULL, "Observations" = 'm6b-old'
                 WHERE "Id" = @id;
                """, conn, (NpgsqlTransaction)tx))
            {
                upd.Parameters.AddWithValue("id", invoiceId);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => upd.ExecuteNonQueryAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Contains("attempt", ex.Message, StringComparison.OrdinalIgnoreCase);
            }
            await tx.RollbackAsync();
        }

        using (tenant.RunAs(storeId, "test-974-m6b-cn"))
        {
            ctx.ChangeTracker.Clear();
            var pay2 = $"pay-m6bc-{storeId:N}"[..28];
            var sub = await ctx.StoreSubscriptions.SingleAsync(s => s.StoreId == storeId);
            var charge = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 80m, pay2, now);
            ctx.SubscriptionCharges.Add(charge);
            var hook = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, pay2, 80m, now);
            ctx.SubscriptionInvoiceHooks.Add(hook);
            await ctx.SaveChangesAsync();
            var inv = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge.Id, hook.Id, pay2, issuer.Id, "Homologacion",
                "80", "20808080801", "M6b CN SA", "Monotributo", 80m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 43, 6202, now);
            inv.MarkAuthorized("CAE-M6BC", DateOnly.FromDateTime(now.AddDays(10)), DateOnly.FromDateTime(now), null, null, now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();

            var nc = PlatformSubscriptionCreditNote.CreatePending(
                storeId, inv.Id, issuer.Id, "Homologacion",
                PlatformSubscriptionCreditNoteReason.Refund, 80m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            nc.AssignNumber(13, 43, 6203, now);
            nc.MarkUnknown("timeout", now);
            nc.RecordFeCompConsultar("<not-found/>", now);
            ctx.PlatformSubscriptionCreditNotes.Add(nc);
            await ctx.SaveChangesAsync();
            creditNoteId = nc.Id;

            ctx.PlatformSubscriptionCreditNoteAttempts.Add(PlatformSubscriptionCreditNoteAttempt.Create(
                storeId, creditNoteId, PlatformSubscriptionCreditNoteAttempt.BuildAttemptKey(6203, "consult", 1), 6203,
                PlatformSubscriptionInvoiceAttemptOutcome.NeverReceivedReleased,
                PlatformSubscriptionInvoiceAttemptReason.NeverReceived,
                fyEnd, retain, now, consultResponseXml: "<not-found/>"));
            await ctx.SaveChangesAsync();
        }

        await using (var tx = await conn.BeginTransactionAsync())
        {
            await using (var upd = new NpgsqlCommand(
                """
                UPDATE "PlatformSubscriptionCreditNotes"
                   SET "Status" = 3, "CbteNro" = NULL, "Observations" = 'm6b-cn-old'
                 WHERE "Id" = @id;
                """, conn, (NpgsqlTransaction)tx))
            {
                upd.Parameters.AddWithValue("id", creditNoteId);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => upd.ExecuteNonQueryAsync());
                Assert.Equal("23514", ex.SqlState);
                Assert.Contains("attempt", ex.Message, StringComparison.OrdinalIgnoreCase);
            }
            await tx.RollbackAsync();
        }
    }

    [Fact]
    public async Task Unknown974_Reviewer_L2_ReleaseInsideSavepoint_SucceedsWithCreatedXactId()
    {
        // H10/L2: CreatedXactId = pg_current_xact_id() so SAVEPOINT inserts still match.
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var pay = $"pay-l2-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "L2974", "Addr", null, null, null, null, null, null, $"l2974-{storeId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"l2-{storeId:N}"[..20],
            cuit: "20707070701",
            legalName: "L2 Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 45,
            automatedRecePointOfSale: 46,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-l2-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-l2"))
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
                "80", "20707070701", "L2 SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 45, 6301, now);
            inv.MarkUnknown("timeout", now);
            inv.RecordFeCompConsultar("<not-found/>", now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var sp = new NpgsqlCommand("SAVEPOINT release_attempt;", conn, (NpgsqlTransaction)tx))
            await sp.ExecuteNonQueryAsync();

        await using (var ins = new NpgsqlCommand(
            """
            INSERT INTO "PlatformSubscriptionInvoiceAttempts" (
                "Id", "StoreId", "InvoiceId", "AttemptKey", "AttemptedCbteNro",
                "Outcome", "ReasonCode", "FiscalYearEnd", "RetainUntil", "LegalHold", "CreatedAt")
            VALUES (
                gen_random_uuid(), @store, @inv, 'l2-savepoint-1', 6301,
                2, 2, @fy, @ret, false, now());
            """, conn, (NpgsqlTransaction)tx))
        {
            ins.Parameters.AddWithValue("store", storeId);
            ins.Parameters.AddWithValue("inv", invoiceId);
            ins.Parameters.AddWithValue("fy", fyEnd);
            ins.Parameters.AddWithValue("ret", retain);
            await ins.ExecuteNonQueryAsync();
        }

        await using (var upd = new NpgsqlCommand(
            """
            UPDATE "PlatformSubscriptionInvoices"
               SET "Status" = 3, "CbteNro" = NULL, "Observations" = 'l2-savepoint'
             WHERE "Id" = @id;
            """, conn, (NpgsqlTransaction)tx))
        {
            upd.Parameters.AddWithValue("id", invoiceId);
            // Must succeed: CreatedXactId matches top-level xid even inside SAVEPOINT.
            Assert.Equal(1, await upd.ExecuteNonQueryAsync());
        }

        await tx.CommitAsync();
    }

    [Fact]
    public async Task Unknown974_Reviewer_Le_RequestingNumberFreeze_AndStoreIdMismatch()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var storeId = Guid.NewGuid();
        var otherStoreId = Guid.NewGuid();
        var pay = $"pay-le-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Le974", "Addr", null, null, null, null, null, null, $"le974-{storeId:N}"[..20], now));
            seed.Stores.Add(new Store(
                otherStoreId, "LeOther", "Addr", null, null, null, null, null, null, $"leo974-{otherStoreId:N}"[..20], now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var issuer = PlatformFiscalIssuer.Create(
            code: $"le-{storeId:N}"[..20],
            cuit: "20606060601",
            legalName: "Le Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: 11,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: 47,
            automatedRecePointOfSale: 48,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: now,
            isActive: false);
        using (tenant.RunAsPlatform("test-974-le-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-974-le"))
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
                "80", "20606060601", "Le SA", "Monotributo", 100m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(11, 47, 6401, now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "PtoVta" = 99 WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal("27000", ex.SqlState);
            Assert.Contains("immutable", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        await using (var cmd = new NpgsqlCommand(
            """UPDATE "PlatformSubscriptionInvoices" SET "CbteNro" = 6402 WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", invoiceId);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal("27000", ex.SqlState);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO "PlatformSubscriptionInvoiceAttempts" (
                "Id", "StoreId", "InvoiceId", "AttemptKey", "AttemptedCbteNro",
                "Outcome", "ReasonCode", "FiscalYearEnd", "RetainUntil", "LegalHold", "CreatedAt")
            VALUES (
                gen_random_uuid(), @other, @inv, 'le-mismatch', 6401,
                2, 2, @fy, @ret, false, now());
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("other", otherStoreId);
            cmd.Parameters.AddWithValue("inv", invoiceId);
            cmd.Parameters.AddWithValue("fy", fyEnd);
            cmd.Parameters.AddWithValue("ret", retain);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal("23503", ex.SqlState);
        }
    }

    [Fact]
    public async Task PurgeExpired_RequiresMatchingStoreGuc_InvoiceAndCreditNote()
    {
        // #1189 / Architect H8 on #1170: the DEFINER purge must bind p_store_id to the ambient
        // transaction-local app.store_id (RunAs) instead of trusting the argument alone.
        var storeId = Guid.NewGuid();
        foreach (var fn in new[]
                 {
                     "platform_subscription_invoice_attempts_purge_expired",
                     "platform_subscription_credit_note_attempts_purge_expired"
                 })
        {
            await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();
            try
            {
                await ExecAsync(conn, "SELECT set_config('app.store_id', '', false);");
                var missing = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync<long>(conn,
                    $"SELECT public.{fn}('{storeId}'::uuid, ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), 10);"));
                Assert.Equal("22023", missing.SqlState);
                Assert.Contains("Store context is required", missing.MessageText, StringComparison.Ordinal);

                await ExecAsync(conn, $"SELECT set_config('app.store_id', '{Guid.NewGuid()}', false);");
                var mismatch = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync<long>(conn,
                    $"SELECT public.{fn}('{storeId}'::uuid, ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), 10);"));
                Assert.Equal("22023", mismatch.SqlState);
                Assert.Contains("Store context mismatch", mismatch.MessageText, StringComparison.Ordinal);

                await ExecAsync(conn, "SELECT set_config('app.store_id', '00000000-0000-0000-0000-000000000000', false);");
                var zeroUuid = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync<long>(conn,
                    $"SELECT public.{fn}('{storeId}'::uuid, ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), 10);"));
                Assert.Equal("22023", zeroUuid.SqlState);
                Assert.Contains("Store context mismatch", zeroUuid.MessageText, StringComparison.Ordinal);

                await ExecAsync(conn, "SELECT set_config('app.store_id', 'not-a-uuid', false);");
                var nonUuid = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync<long>(conn,
                    $"SELECT public.{fn}('{storeId}'::uuid, ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), 10);"));
                Assert.Equal("22023", nonUuid.SqlState);
                Assert.Contains("Store context is required", nonUuid.MessageText, StringComparison.Ordinal);

                await ExecAsync(conn, $"SELECT set_config('app.store_id', '{storeId}', false);");
                Assert.Equal(0L, await ScalarAsync<long>(conn,
                    $"SELECT public.{fn}('{storeId}'::uuid, ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), 10);"));
            }
            finally
            {
                await ExecAsync(conn, "SELECT set_config('app.store_id', '', false);");
            }
        }
    }

    [Fact]
    public async Task PurgeExpired_WithMatchingGuc_DeletesOnlyExpiredNonLegalHoldRows()
    {
        // Retention formula is fiscalYearEnd + 10y, so an old fiscal year gives a past RetainUntil.
        var (storeId, invoiceId) = await SeedExpiredInvoiceAttemptsAsync();
        var (otherStoreId, otherInvoiceId) = await SeedExpiredInvoiceAttemptsAsync();

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        try
        {
            await ExecAsync(conn, $"SELECT set_config('app.store_id', '{storeId}', false);");
            var deleted = await ScalarAsync<long>(conn,
                $"SELECT public.platform_subscription_invoice_attempts_purge_expired('{storeId}'::uuid, ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), 10);");
            Assert.Equal(1L, deleted);

            var remaining = await ScalarAsync<long>(conn,
                $"""SELECT count(*) FROM public."PlatformSubscriptionInvoiceAttempts" WHERE "InvoiceId" = '{invoiceId}'::uuid;""");
            Assert.Equal(1L, remaining);
            Assert.Equal(1L, await ScalarAsync<long>(conn,
                $"""SELECT count(*) FROM public."PlatformSubscriptionInvoiceAttempts" WHERE "InvoiceId" = '{invoiceId}'::uuid AND "LegalHold";"""));
            // Another store's expired attempts are untouched (guard binds p_store_id to the GUC).
            Assert.Equal(2L, await ScalarAsync<long>(conn,
                $"""SELECT count(*) FROM public."PlatformSubscriptionInvoiceAttempts" WHERE "InvoiceId" = '{otherInvoiceId}'::uuid;"""));
            Assert.True(otherStoreId != storeId);
        }
        finally
        {
            await ExecAsync(conn, "SELECT set_config('app.store_id', '', false);");
        }
    }

    [Fact]
    public async Task Unknown974_Architect_H10_PgCurrentXactIdCast_WorksOnTestImage()
    {
        // Prod Azure Flexible Server is PG ≥15; Api.Tests use postgres:16 (same major family).
        // pg_current_xact_id()::xid and xid8 DEFAULT are PG13+.
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var ver = new NpgsqlCommand("SHOW server_version_num;", conn))
        {
            var v = int.Parse((string)(await ver.ExecuteScalarAsync())!);
            Assert.True(v >= 150000, $"expected PG≥15, got {v}");
        }

        await using var cmd = new NpgsqlCommand(
            """
            SELECT pg_current_xact_id()::xid AS top_xid,
                   pg_typeof(pg_current_xact_id())::text AS xid8_type,
                   pg_typeof(pg_current_xact_id()::xid)::text AS xid_type;
            """,
            conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("xid8", reader.GetString(1));
        Assert.Equal("xid", reader.GetString(2));
    }


    private async Task<(Guid StoreId, Guid InvoiceId)> SeedExpiredInvoiceAttemptsAsync()
    {
        var now = DateTime.UtcNow;
        var storeId = Guid.NewGuid();
        var fyEnd = new DateOnly(2015, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, fiscalArchiveYears: 10);
        var paymentId = $"pay-1189-{storeId:N}"[..28];

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Purge1189", "Addr", null, null, null, null, null, null,
                $"p1189-{storeId:N}"[..20], now));
            if (!await seed.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            {
                seed.SubscriptionPlans.Add(SubscriptionPlan.Create(
                    SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999m, 0m, 1_500_001m,
                    isSelfServe: true, now));
            }
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);

        var issuer = PlatformFiscalIssuer.Create(
            code: $"issuer-{storeId:N}"[..20],
            cuit: "20111111112",
            legalName: "Purge Issuer",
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
        using (tenant.RunAsPlatform("test-1189-issuer"))
        {
            ctx.PlatformFiscalIssuers.Add(issuer);
            await ctx.SaveChangesAsync();
        }

        Guid invoiceId;
        using (tenant.RunAs(storeId, "test-1189-invoice"))
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);
            var charge = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 19999m, paymentId, now);
            ctx.SubscriptionCharges.Add(charge);
            var hook = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, paymentId, 19999m, now);
            ctx.SubscriptionInvoiceHooks.Add(hook);
            await ctx.SaveChangesAsync();

            var inv = PlatformSubscriptionInvoice.CreatePending(
                storeId, sub.Id, charge.Id, hook.Id, paymentId, issuer.Id, "Homologacion",
                "80", "20111111112", "Receiver SA", "Monotributo", 19999m,
                "ManualComprobantesEnLinea", fyEnd, retain, now);
            inv.AssignNumber(1, 11, 9001, now);
            ctx.PlatformSubscriptionInvoices.Add(inv);
            await ctx.SaveChangesAsync();
            invoiceId = inv.Id;

            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, inv.Id, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(9001, "issue", 1),
                9001, PlatformSubscriptionInvoiceAttemptOutcome.RejectedClearR,
                PlatformSubscriptionInvoiceAttemptReason.ClearRejectedR, fyEnd, retain, now));
            ctx.PlatformSubscriptionInvoiceAttempts.Add(PlatformSubscriptionInvoiceAttempt.Create(
                storeId, inv.Id, PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(9001, "consult", 1),
                9001, PlatformSubscriptionInvoiceAttemptOutcome.RejectedClearR,
                PlatformSubscriptionInvoiceAttemptReason.ClearRejectedR, fyEnd, retain, now,
                legalHold: true));
            await ctx.SaveChangesAsync();
        }

        return (storeId, invoiceId);
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }
}
