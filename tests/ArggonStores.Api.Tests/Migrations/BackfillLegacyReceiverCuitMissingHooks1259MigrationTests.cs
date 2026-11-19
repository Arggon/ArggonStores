using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #1259 Data: one-shot Failed+RECEIVER_CUIT_MISSING → NeedsReceptor backfill
/// (<c>20261110013000_BackfillLegacyReceiverCuitMissingHooks1259</c>), parent
/// <c>20261110002435_AddStoreReceptorProfile974</c>. Each UPDATE is Id+StoreId
/// scoped; CAE / reserved number / invoice rows stay Failed; the procedure is
/// dropped at the end of Up; re-applying Up writes no second audit for already-moved
/// rows; Down is a no-op (Status 3 stays so #1266's 55000 guard still holds);
/// each moved hook gets a PlatformAudits row with no CUIT/DNI in jsonb.
/// </summary>
[RequiresUnmigratedDatabase]
public sealed class BackfillLegacyReceiverCuitMissingHooks1259MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<BackfillLegacyReceiverCuitMissingHooks1259MigrationTests>>
{
    private const string Tripwire = "20261109202237_AddMonotributoTripwireAudits974";
    private const string Parent = "20261110002435_AddStoreReceptorProfile974";
    private const string Backfill = "20261110013000_BackfillLegacyReceiverCuitMissingHooks1259";
    private const string Procedure = "backfill_legacy_receiver_cuit_missing_hooks_1259";
    private const string AuditAction = "billing.hook.legacy-needs-receptor-backfill";
    private const string AuditActorOid = "migration-1259-legacy-needs-receptor";
    private const string AuditActorTid = "arggonstores-migration";
    private const string AuditReason = "legacy RECEIVER_CUIT_MISSING backfill Failed→NeedsReceptor";
    private const string ErrorReceiverCuitMissing = "RECEIVER_CUIT_MISSING";
    private static readonly Guid PlanId = Guid.Parse("a9730000-0000-4000-8000-0000000000b0");
    private static readonly DateTime Now = new(2026, 11, 10, 1, 30, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<BackfillLegacyReceiverCuitMissingHooks1259MigrationTests> _fixture;

    public BackfillLegacyReceiverCuitMissingHooks1259MigrationTests(
        PostgreSqlDatabaseFixture<BackfillLegacyReceiverCuitMissingHooks1259MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task Up_MovesEligibleHook_WritesAudit_AndLeavesExclusions()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();
        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Parent);

        var storeA = Guid.Parse("12590001-0000-4000-8000-000000000001");
        var storeB = Guid.Parse("12590002-0000-4000-8000-000000000002");
        await SeedStoreAsync(storeA, "Backfill A", "bf-a-1259");
        await SeedStoreAsync(storeB, "Backfill B", "bf-b-1259");

        var eligible = await SeedHookAsync(storeA, "pay-eligible", status: 2, error: ErrorReceiverCuitMissing);
        var excludedCae = await SeedHookAsync(storeA, "pay-cae", status: 2, error: ErrorReceiverCuitMissing,
            fiscalDocumentId: Guid.Parse("1259cae0-0000-4000-8000-000000000001"));
        var excludedReserved = await SeedHookAsync(storeA, "pay-reserved", status: 2, error: ErrorReceiverCuitMissing);
        await SeedInvoiceAsync(storeA, excludedReserved, cbteNro: 7, cae: null);
        var excludedInvoice = await SeedHookAsync(storeA, "pay-invoice", status: 2, error: ErrorReceiverCuitMissing);
        await SeedInvoiceAsync(storeA, excludedInvoice, cbteNro: null, cae: null);
        var otherCode = await SeedHookAsync(storeA, "pay-issuer", status: 2, error: "ISSUER_NOT_CONFIGURED");
        var productNeedsReceptor = await SeedHookAsync(storeA, "pay-already-nr", status: 3, error: ErrorReceiverCuitMissing);
        var otherStoreEligible = await SeedHookAsync(storeB, "pay-store-b", status: 2, error: ErrorReceiverCuitMissing);

        await migrator.MigrateAsync(Backfill);

        Assert.Equal(3, await HookStatusAsync(eligible));
        Assert.Equal(ErrorReceiverCuitMissing, await HookErrorAsync(eligible));
        Assert.Equal(2, await HookStatusAsync(excludedCae));
        Assert.Equal(2, await HookStatusAsync(excludedReserved));
        Assert.Equal(2, await HookStatusAsync(excludedInvoice));
        Assert.Equal(2, await HookStatusAsync(otherCode));
        Assert.Equal(3, await HookStatusAsync(productNeedsReceptor));
        Assert.Equal(3, await HookStatusAsync(otherStoreEligible));

        Assert.Equal(2, await AuditCountAsync());
        await AssertAuditAsync(eligible, storeA);
        await AssertAuditAsync(otherStoreEligible, storeB);
        Assert.Equal(0, await AuditCountForHookAsync(productNeedsReceptor));
        Assert.Equal(0, await AuditCountForHookAsync(excludedCae));
        Assert.Equal(0, await AuditCountForHookAsync(excludedReserved));
        Assert.Equal(0, await AuditCountForHookAsync(excludedInvoice));
        Assert.False(await ProcedureExistsAsync());
    }

    [Fact]
    public async Task Down_IsNoOp_KeepsStatus3_AndReUpWritesNoDuplicateAudit()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();
        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Parent);

        var storeId = Guid.Parse("12590031-0000-4000-8000-000000000031");
        await SeedStoreAsync(storeId, "UpDown", "bf-ud-1259");
        var eligible = await SeedHookAsync(storeId, "pay-ud-eligible", status: 2, error: ErrorReceiverCuitMissing);
        var productNr = await SeedHookAsync(storeId, "pay-ud-product", status: 3, error: ErrorReceiverCuitMissing);

        await migrator.MigrateAsync(Backfill);
        Assert.Equal(3, await HookStatusAsync(eligible));
        Assert.Equal(3, await HookStatusAsync(productNr));
        Assert.Equal(1, await AuditCountAsync());
        Assert.False(await ProcedureExistsAsync());

        // Down is a documented no-op: it must not demote Status 3 (backfill-moved
        // or product-path). PlatformAudits is append-only. The procedure is already gone.
        await migrator.MigrateAsync(Parent);
        Assert.Equal(3, await HookStatusAsync(eligible));
        Assert.Equal(3, await HookStatusAsync(productNr));
        Assert.Equal(1, await AuditCountAsync());
        Assert.False(await ProcedureExistsAsync());

        await migrator.MigrateAsync(Backfill);
        Assert.Equal(3, await HookStatusAsync(eligible));
        Assert.Equal(3, await HookStatusAsync(productNr));
        Assert.Equal(1, await AuditCountAsync());
        Assert.Equal(1, await AuditCountForHookAsync(eligible));
        Assert.False(await ProcedureExistsAsync());
        await AssertAuditAsync(eligible, storeId);
    }

    [Fact]
    public async Task DownPast1266_WhenBackfillMovedStatus3Exists_Raises55000()
    {
        await using var context = _fixture.CreateContext();
        var migrator = context.GetService<IMigrator>();
        await context.Database.EnsureDeletedAsync();
        await migrator.MigrateAsync(Parent);

        var storeId = Guid.Parse("12590041-0000-4000-8000-000000000041");
        await SeedStoreAsync(storeId, "Guard55000", "bf-55000-1259");
        var eligible = await SeedHookAsync(storeId, "pay-55000", status: 2, error: ErrorReceiverCuitMissing);

        await migrator.MigrateAsync(Backfill);
        Assert.Equal(3, await HookStatusAsync(eligible));
        Assert.Equal(1, await AuditCountAsync());
        Assert.False(await ProcedureExistsAsync());

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync(Tripwire));
        var pg = FindPostgresException(ex);
        Assert.NotNull(pg);
        Assert.Equal("55000", pg.SqlState);
        Assert.Contains("NeedsReceptor hooks (Status=3)", pg.Message, StringComparison.Ordinal);
        Assert.Contains("keep the migration and roll back only the app", pg.Message, StringComparison.Ordinal);
        Assert.Contains("Gonzalo's explicit OK", pg.Message, StringComparison.Ordinal);
        Assert.Contains("FECompConsultar", pg.Message, StringComparison.Ordinal);
        Assert.Contains(
            "docs/runbooks/migrate-before-deploy.md#974-receptor-profile-and-invoice-snapshot",
            pg.Message,
            StringComparison.Ordinal);

        Assert.Equal(3, await HookStatusAsync(eligible));
        Assert.Equal(1, await AuditCountAsync());
        Assert.True(await ColumnExistsAsync("Stores", "ReceptorDocNro"));
        Assert.True(await ColumnExistsAsync("PlatformSubscriptionInvoices", "CondicionIvaReceptorId"));
        Assert.True(await ScalarAsync<bool>(
            """SELECT EXISTS (SELECT 1 FROM "SubscriptionInvoiceHooks" WHERE "Status" = 3)"""));
    }

    private async Task SeedStoreAsync(Guid storeId, string name, string subdomain)
    {
        await ExecAsync(
            """
            INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, '1 Backfill St', $3, TRUE, $4, $4)
            """,
            storeId, name, subdomain, Now);
    }

    private async Task<Guid> SeedHookAsync(
        Guid storeId,
        string paymentId,
        int status,
        string? error,
        Guid? fiscalDocumentId = null)
    {
        var hookId = Guid.NewGuid();
        var subId = await EnsureSubscriptionAsync(storeId);
        await ExecAsync(
            """
            INSERT INTO "SubscriptionInvoiceHooks"
                ("Id", "StoreId", "StoreSubscriptionId", "AuthorizedPaymentId",
                 "AmountArs", "Status", "LastErrorCode", "FiscalDocumentId", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, $3, $4, 19999.00, $5, $6, $7, $8, $8)
            """,
            hookId, storeId, subId, paymentId, status, (object?)error ?? DBNull.Value,
            (object?)fiscalDocumentId ?? DBNull.Value, Now);
        return hookId;
    }

    private async Task SeedInvoiceAsync(Guid storeId, Guid hookId, long? cbteNro, string? cae)
    {
        var subId = await ScalarAsync<Guid>(
            """SELECT "StoreSubscriptionId" FROM "SubscriptionInvoiceHooks" WHERE "Id" = $1""",
            hookId);
        var chargeId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var issuerId = await EnsureIssuerAsync();
        await ExecAsync(
            """
            INSERT INTO "SubscriptionCharges"
                ("Id", "StoreId", "StoreSubscriptionId", "PlanId", "AmountArs", "Currency",
                 "Status", "RefundPending", "ProviderPaymentId", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, $3, $4, 19999.00, 'ARS', 'Approved', FALSE, $5, $6, $6)
            """,
            chargeId, storeId, subId, PlanId,
            "pay-" + hookId.ToString("N")[..12], Now);
        await ExecAsync(
            """
            INSERT INTO "PlatformSubscriptionInvoices"
                ("Id", "StoreId", "StoreSubscriptionId", "SubscriptionChargeId",
                 "SubscriptionInvoiceHookId", "AuthorizedPaymentId", "IssuerId", "Environment",
                 "ReceiverDocTipo", "ReceiverDocNro", "ReceiverName", "ReceiverIvaCondition",
                 "AmountArs", "Currency", "Status", "IssuingMode", "CreatedAt", "UpdatedAt",
                 "FiscalYearEnd", "RetainUntil", "CbteNro", "Cae")
            VALUES ($1, $2, $3, $4, $5, $6, $7, 'Production',
                    '80', '20111111112', 'Ana Pérez', 'Monotributo',
                    19999.00, 'ARS', 0, 'ManualComprobantesEnLinea', $8, $8,
                    DATE '2026-12-31', DATE '2031-12-31', $9, $10)
            """,
            invoiceId, storeId, subId, chargeId, hookId,
            "pay-" + hookId.ToString("N")[..12], issuerId, Now,
            (object?)cbteNro ?? DBNull.Value, (object?)cae ?? DBNull.Value);
    }

    private async Task AssertAuditAsync(Guid hookId, Guid storeId)
    {
        Assert.Equal(1, await AuditCountForHookAsync(hookId));
        Assert.Equal(AuditActorOid, await ScalarAsync<string>(
            """
            SELECT "ActorOid" FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString()));
        Assert.Equal(AuditActorTid, await ScalarAsync<string>(
            """
            SELECT "ActorTid" FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString()));
        Assert.Equal(AuditReason, await ScalarAsync<string>(
            """
            SELECT "Reason" FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString()));
        Assert.Equal("SubscriptionInvoiceHook", await ScalarAsync<string>(
            """
            SELECT "ResourceType" FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString()));
        var storeInAudit = await ScalarAsync<Guid>(
            """
            SELECT ("BeforeJson"->>'storeId')::uuid FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString());
        Assert.Equal(storeId, storeInAudit);
        var hookInAudit = await ScalarAsync<Guid>(
            """
            SELECT ("AfterJson"->>'hookId')::uuid FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString());
        Assert.Equal(hookId, hookInAudit);
        Assert.Equal(2, await ScalarAsync<int>(
            """
            SELECT ("BeforeJson"->>'status')::int FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString()));
        Assert.Equal(3, await ScalarAsync<int>(
            """
            SELECT ("AfterJson"->>'status')::int FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString()));

        var beforeJson = await ScalarAsync<string>(
            """
            SELECT "BeforeJson"::text FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString());
        var afterJson = await ScalarAsync<string>(
            """
            SELECT "AfterJson"::text FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString());
        // Payload is status / lastErrorCode / storeId / hookId only. The reason
        // code RECEIVER_CUIT_MISSING is allowed; raw CUIT/DNI/name must not leak
        // (fixture invoices use 20111111112 / Ana Pérez).
        AssertNoReceptorPii(beforeJson);
        AssertNoReceptorPii(afterJson);
        Assert.Equal(4, await ScalarAsync<int>(
            """
            SELECT (SELECT COUNT(*) FROM jsonb_object_keys("BeforeJson"))::int
            FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString()));
        Assert.Equal(4, await ScalarAsync<int>(
            """
            SELECT (SELECT COUNT(*) FROM jsonb_object_keys("AfterJson"))::int
            FROM "PlatformAudits"
            WHERE "Action" = $1 AND "ResourceId" = $2
            """,
            AuditAction, hookId.ToString()));
    }

    private static void AssertNoReceptorPii(string? json)
    {
        Assert.False(string.IsNullOrWhiteSpace(json));
        Assert.DoesNotContain("20111111112", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Ana Pérez", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Ana Perez", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("docNro", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("docTipo", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("legalName", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("receptorName", json, StringComparison.OrdinalIgnoreCase);
    }

    private Task<int> HookStatusAsync(Guid hookId) =>
        ScalarAsync<int>("""SELECT "Status" FROM "SubscriptionInvoiceHooks" WHERE "Id" = $1""", hookId);

    private Task<string?> HookErrorAsync(Guid hookId) =>
        ScalarAsync<string?>("""SELECT "LastErrorCode" FROM "SubscriptionInvoiceHooks" WHERE "Id" = $1""", hookId);

    private Task<int> AuditCountAsync() =>
        ScalarAsync<int>("""SELECT COUNT(*)::int FROM "PlatformAudits" WHERE "Action" = $1""", AuditAction);

    private Task<int> AuditCountForHookAsync(Guid hookId) =>
        ScalarAsync<int>(
            """SELECT COUNT(*)::int FROM "PlatformAudits" WHERE "Action" = $1 AND "ResourceId" = $2""",
            AuditAction, hookId.ToString());

    private async Task<bool> ProcedureExistsAsync()
    {
        var n = await ScalarAsync<int>(
            """
            SELECT COUNT(*)::int FROM pg_proc p
            JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE n.nspname = 'public' AND p.proname = $1
            """,
            Procedure);
        return n == 1;
    }

    private async Task<bool> ColumnExistsAsync(string table, string column)
    {
        var n = await ScalarAsync<int>(
            """
            SELECT COUNT(*)::int
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = $1 AND column_name = $2
            """,
            table, column);
        return n == 1;
    }

    private static PostgresException? FindPostgresException(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is PostgresException pg)
                return pg;
            ex = ex.InnerException;
        }

        return null;
    }

    private async Task<Guid> EnsureSubscriptionAsync(Guid storeId)
    {
        var existing = await ScalarAsync<Guid?>(
            """SELECT "Id" FROM "StoreSubscriptions" WHERE "StoreId" = $1""",
            storeId);
        if (existing is Guid id && id != Guid.Empty)
            return id;

        var subId = Guid.NewGuid();
        var trialEnd = Now.AddMonths(3);
        var externalRef = "store:" + storeId.ToString();
        await ExecAsync(
            """
            INSERT INTO "StoreSubscriptions"
                ("Id", "StoreId", "PlanId", "Status", "ExternalReference",
                 "TrialStartedAt", "TrialEndsAt", "BandDowngradeStreak", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, $3, 0, $4, $5, $6, 0, $5, $5)
            """,
            subId, storeId, PlanId, externalRef, Now, trialEnd);
        return subId;
    }

    private async Task<Guid> EnsureIssuerAsync()
    {
        var existing = await ScalarAsync<Guid?>(
            """
            SELECT "Id" FROM "PlatformFiscalIssuers" WHERE "Code" = 'backfill-1259-issuer'
            """);
        if (existing is Guid id && id != Guid.Empty)
            return id;

        var issuerId = Guid.Parse("1259a15e-0000-4000-8000-000000000015");
        await ExecAsync(
            """
            INSERT INTO "PlatformFiscalIssuers"
                ("Id", "Code", "Cuit", "LegalName", "IvaCondition", "DefaultInvoiceLetter",
                 "DefaultCbteTipo", "DefaultCreditNoteCbteTipo", "ManualPointOfSale",
                 "AutomatedRecePointOfSale", "Environment", "IssuingMode", "IsActive",
                 "CreatedAt", "UpdatedAt")
            VALUES ($1, 'backfill-1259-issuer', '20111111112', 'Backfill Issuer', 'Monotributo',
                    'C', 11, 13, 1, 2, 'Production', 'ManualComprobantesEnLinea', TRUE, $2, $2)
            """,
            issuerId, Now);
        return issuerId;
    }

    private async Task ExecAsync(string sql, params object[] values)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < values.Length; i++)
            cmd.Parameters.AddWithValue(values[i]);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<T> ScalarAsync<T>(string sql, params object[] values)
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        for (var i = 0; i < values.Length; i++)
            cmd.Parameters.AddWithValue(values[i]);
        var result = await cmd.ExecuteScalarAsync();
        if (result is null or DBNull)
            return default!;
        return (T)result;
    }
}
