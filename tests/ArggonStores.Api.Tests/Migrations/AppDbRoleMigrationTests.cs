using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #853 (#815 T0a, ADR-0008): the API connects as a login that is only a member of the
/// non-owner group role <c>arggon_app</c>; the migrator (here the container superuser) owns
/// the tables. These tests run as that real non-owner login.
/// </summary>
public class AppDbRoleMigrationTests : IClassFixture<IsolatedPostgreSqlDatabaseFixture<AppDbRoleMigrationTests>>
{
    private readonly IsolatedPostgreSqlDatabaseFixture<AppDbRoleMigrationTests> _fixture;

    public AppDbRoleMigrationTests(IsolatedPostgreSqlDatabaseFixture<AppDbRoleMigrationTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task AppLogin_HasDml_OnAppTables_ButNoDdlOrTruncate()
    {
        await using var app = await OpenAsAppLoginAsync();

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"Stores\";") >= 0);
        await ExecAsync(app, "UPDATE \"Stores\" SET \"Name\" = \"Name\" WHERE false;");
        await ExecAsync(app, "DELETE FROM \"Stores\" WHERE false;");

        await AssertDeniedAsync(app, "CREATE TABLE app_ddl_853 (id int);");
        await AssertDeniedAsync(app, "ALTER TABLE \"Stores\" ADD COLUMN x int;");
        await AssertDeniedAsync(app, "TRUNCATE \"Stores\";");
        await AssertDeniedAsync(app, "INSERT INTO \"__EFMigrationsHistory\" VALUES ('x', 'y');");
    }

    [Fact]
    public async Task AppLogin_CannotUpdateOrDelete_AppendOnlyHistory()
    {
        await using var app = await OpenAsAppLoginAsync();

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"OrderAttentionHistory\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"OrderAttentionHistory\" SET \"StoreId\" = \"StoreId\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"OrderAttentionHistory\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"StoreSubscriptionEvents\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"StoreSubscriptionEvents\" SET \"StoreId\" = \"StoreId\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"StoreSubscriptionEvents\" WHERE false;");
        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"SubscriptionCancellationRequests\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"SubscriptionCancellationRequests\" SET \"StoreId\" = \"StoreId\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionCancellationRequests\" WHERE false;");
        await AssertDeniedAsync(app, "TRUNCATE \"SubscriptionCancellationRequests\";");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"SubscriptionConstancias\";") >= 0);
        // #745 B2: identity/content frozen; column UPDATE only RetainUntil/LegalHold; no table-level UPDATE.
        await AssertDeniedAsync(app, "UPDATE \"SubscriptionConstancias\" SET \"StoreId\" = \"StoreId\" WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"SubscriptionConstancias\" SET \"ContentBody\" = \"ContentBody\" WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"SubscriptionConstancias\" SET \"DecidedAt\" = \"DecidedAt\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionConstancias\" WHERE false;");
        await AssertDeniedAsync(app, "TRUNCATE \"SubscriptionConstancias\";");
        Assert.False(await ScalarAsync<bool>(app,
            """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.table_privileges
                WHERE grantee = current_user
                  AND table_schema = 'public'
                  AND table_name = 'SubscriptionConstancias'
                  AND privilege_type = 'UPDATE');
            """));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."SubscriptionConstancias"', 'RetainUntil', 'UPDATE');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."SubscriptionConstancias"', 'LegalHold', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."SubscriptionConstancias"', 'ContentBody', 'UPDATE');"""));
        foreach (var col in new[]
                 {
                     "Id", "StoreId", "StoreSubscriptionId", "CancellationRequestId",
                     "Kind", "TramiteId", "RequestedAt", "DueByAt", "Channel", "DeliveryStatus",
                     "TemplateKey", "CreatedAt", "DecidedAt", "EffectiveAt"
                 })
        {
            Assert.False(
                await ScalarAsync<bool>(app,
                    $"""SELECT has_column_privilege(current_user, 'public."SubscriptionConstancias"', '{col}', 'UPDATE');"""),
                col);
        }
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_function_privilege(current_user, 'public.subscription_constancia_release_legal_hold(uuid, text, uuid)', 'EXECUTE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."SubscriptionConstanciaRetentionEvents"', 'INSERT');"""));

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"SubscriptionConstanciaDeliveries\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"SubscriptionConstanciaDeliveries\" SET \"StoreId\" = \"StoreId\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionConstanciaDeliveries\" WHERE false;");
        await AssertDeniedAsync(app, "TRUNCATE \"SubscriptionConstanciaDeliveries\";");
        // #1005b / Architect M2: deliveries are SELECT/INSERT only; constancias have no table-level UPDATE
        // (#1181 may add column UPDATE on retention cols — leave that to Data; do not assert columns here).
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."SubscriptionConstanciaDeliveries"', 'SELECT');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."SubscriptionConstanciaDeliveries"', 'INSERT');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."SubscriptionConstanciaDeliveries"', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app, """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.table_privileges
                WHERE grantee = 'arggon_app'
                  AND table_schema = 'public'
                  AND table_name = 'SubscriptionConstancias'
                  AND privilege_type = 'UPDATE');
            """));

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"EmailSendRecords\";") >= 0);
        await AssertDeniedAsync(app, "DELETE FROM \"EmailSendRecords\" WHERE false;");
        await AssertDeniedAsync(app, "TRUNCATE \"EmailSendRecords\";");
        // Architect M2 / Data L1 / Reviewer L-n2 / Security P3: column-scoped UPDATE; no table-level UPDATE.
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."EmailSendRecords"', 'UPDATE');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."EmailSendRecords"', 'Status', 'UPDATE');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."EmailSendRecords"', 'ProviderMessageId', 'UPDATE');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."EmailSendRecords"', 'ErrorCode', 'UPDATE');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."EmailSendRecords"', 'UpdatedAt', 'UPDATE');"""));
        foreach (var col in new[] { "Id", "StoreId", "IdempotencyKey", "MaskedTo", "MessageType", "CreatedAt" })
        {
            Assert.False(await ScalarAsync<bool>(app,
                $"""SELECT has_column_privilege(current_user, 'public."EmailSendRecords"', '{col}', 'UPDATE');"""));
        }
        await AssertDeniedAsync(app, "UPDATE \"EmailSendRecords\" SET \"StoreId\" = \"StoreId\" WHERE false;");

        // Deliveries: SELECT/INSERT only — deny UPDATE on every column (Architect M2).
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."SubscriptionConstanciaDeliveries"', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app, """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.columns c
                WHERE c.table_schema = 'public' AND c.table_name = 'SubscriptionConstanciaDeliveries'
                  AND has_column_privilege(current_user, 'public."SubscriptionConstanciaDeliveries"', c.column_name, 'UPDATE'));
            """));

        // #1180 grants nothing on SubscriptionConstancias UPDATE — #1181 owns column grants.
        // Still assert no table-level UPDATE (already above) and deny StoreId UPDATE.
        await AssertDeniedAsync(app, "UPDATE \"SubscriptionConstancias\" SET \"StoreId\" = \"StoreId\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"MerchantAgreementAcceptances\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"MerchantAgreementAcceptances\" SET \"StoreId\" = \"StoreId\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"MerchantAgreementAcceptances\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"MerchantAgreementDocuments\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"MerchantAgreementDocuments\" SET \"Version\" = \"Version\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"MerchantAgreementDocuments\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"FiscalArchiveBillingCharges\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"FiscalArchiveBillingCharges\" SET \"Currency\" = \"Currency\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"FiscalArchiveBillingCharges\" WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"FiscalArchiveBillingEvents\" SET \"Reason\" = \"Reason\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"FiscalArchiveBillingEvents\" WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"FiscalArchiveMpPayments\" SET \"Status\" = \"Status\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"FiscalArchiveMpPayments\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"StoreLegalHoldEvents\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"StoreLegalHoldEvents\" SET \"Actor\" = \"Actor\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"StoreLegalHoldEvents\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"StoreOperationalPurgeStates\";") >= 0);
        await AssertDeniedAsync(app, "DELETE FROM \"StoreOperationalPurgeStates\" WHERE false;");
        // #1143 Security P2 / Reviewer M1: SELECT-only — no INSERT/UPDATE on purge-state security columns.
        await AssertDeniedAsync(app, """
            INSERT INTO "StoreOperationalPurgeStates"
                ("StoreId", "SuspendedAt", "PurgeEligibleAt", "ExportCompletedAt",
                 "Status", "CreatedAt", "UpdatedAt")
            VALUES (gen_random_uuid(), now(), now() + interval '90 days', NULL, 0, now(), now());
            """);
        await AssertDeniedAsync(app, "UPDATE \"StoreOperationalPurgeStates\" SET \"ExportCompletedAt\" = now() WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"StoreOperationalPurgeStates\" SET \"SuspendedAt\" = now() WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"StoreOperationalPurgeStates\" SET \"PurgeEligibleAt\" = now() WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"StoreOperationalPurgeStates\" SET \"Status\" = 0 WHERE false;");
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'INSERT');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'StoreId', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'SuspendedAt', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'PurgeEligibleAt', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'ExportCompletedAt', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'Status', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'LastCompletedStep', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'CountsJson', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'CreatedAt', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'UpdatedAt', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."StoreOperationalPurgeStates"', 'ConsumedAuthorizationId', 'UPDATE');"""));
        Assert.True(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.purge_state_mark_export_completed(uuid,timestamptz,timestamptz,text,text,uuid)'::regprocedure, 'EXECUTE');"));
        Assert.True(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.purge_state_ensure_pending(uuid,timestamptz,timestamptz)'::regprocedure, 'EXECUTE');"));
        Assert.True(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.purge_state_transition(uuid,text,text,text,uuid)'::regprocedure, 'EXECUTE');"));
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege('public', 'public.purge_state_mark_export_completed(uuid,timestamptz,timestamptz,text,text,uuid)'::regprocedure, 'EXECUTE');"));
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege('public', 'public.purge_state_ensure_pending(uuid,timestamptz,timestamptz)'::regprocedure, 'EXECUTE');"));
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege('public', 'public.purge_state_transition(uuid,text,text,text,uuid)'::regprocedure, 'EXECUTE');"));
        Assert.True(await ScalarAsync<bool>(app,
            """
            SELECT p.prosecdef AND EXISTS (
                  SELECT 1 FROM unnest(p.proconfig) cfg
                  WHERE cfg IN ('search_path=pg_catalog, public', 'search_path=pg_catalog,public', 'search_path=pg_catalog, public, pg_temp', 'search_path=pg_catalog,public,pg_temp'))
               FROM pg_proc p
               WHERE p.pronamespace = 'public'::regnamespace AND p.proname = 'purge_state_mark_export_completed';
            """));
        Assert.True(await ScalarAsync<bool>(app,
            """
            SELECT bool_and(p.prosecdef AND EXISTS (
                  SELECT 1 FROM unnest(p.proconfig) cfg
                  WHERE cfg IN ('search_path=pg_catalog, public', 'search_path=pg_catalog,public', 'search_path=pg_catalog, public, pg_temp', 'search_path=pg_catalog,public,pg_temp')))
               FROM pg_proc p
               WHERE p.pronamespace = 'public'::regnamespace
                 AND p.proname IN ('purge_state_ensure_pending', 'purge_state_transition');
            """));

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"OperationalPurgeStepAudits\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"OperationalPurgeStepAudits\" SET \"Step\" = \"Step\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"OperationalPurgeStepAudits\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"OperationalPurgeAuthorizations\";") >= 0);
        // #1003b-auth Security P2: INSERT revoked — mint only via purge_authorization_mint.
        await AssertDeniedAsync(app, "INSERT INTO \"OperationalPurgeAuthorizations\" SELECT * FROM \"OperationalPurgeAuthorizations\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"OperationalPurgeAuthorizations\" WHERE false;");
        // Non-consume column UPDATE denied by missing column privilege (and trigger if a row existed).
        await AssertDeniedAsync(app, "UPDATE \"OperationalPurgeAuthorizations\" SET \"Reason\" = \"Reason\" WHERE false;");
        // Mint function: EXECUTE for app, not PUBLIC; SECURITY DEFINER with pinned search_path.
        Assert.True(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)'::regprocedure, 'EXECUTE');"));
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege('public', 'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)'::regprocedure, 'EXECUTE');"));
        Assert.True(await ScalarAsync<bool>(app,
            """
            SELECT p.prosecdef AND EXISTS (
                  SELECT 1 FROM unnest(p.proconfig) cfg
                  WHERE cfg IN ('search_path=pg_catalog, public', 'search_path=pg_catalog,public', 'search_path=pg_catalog, public, pg_temp', 'search_path=pg_catalog,public,pg_temp'))
               FROM pg_proc p
               WHERE p.pronamespace = 'public'::regnamespace AND p.proname = 'purge_authorization_mint';
            """));

        // #1003b: BEFORE TRUNCATE guards + REVOKE — app role must still be denied.
        await AssertDeniedAsync(app, "TRUNCATE \"FiscalArchiveBillingCharges\";");
        await AssertDeniedAsync(app, "TRUNCATE \"FiscalArchiveBillingEvents\";");
        await AssertDeniedAsync(app, "TRUNCATE \"FiscalArchiveMpPayments\";");
        await AssertDeniedAsync(app, "TRUNCATE \"StoreLegalHoldEvents\";");
        await AssertDeniedAsync(app, "TRUNCATE \"OperationalPurgeStepAudits\";");
        await AssertDeniedAsync(app, "TRUNCATE \"OperationalPurgeAuthorizations\";");

        // #1093 S4 — PlatformAudits insert-only (Data low).
        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"PlatformAudits\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"PlatformAudits\" SET \"Reason\" = \"Reason\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"PlatformAudits\" WHERE false;");
        await AssertDeniedAsync(app, "TRUNCATE \"PlatformAudits\";");
    }

    [Fact]
    public async Task AppLogin_CannotUpdateMoneyCriticalColumns_OnSubscriptionChargeRefundAttempts()
    {
        // #1219 (Security P2, money path): no table-level UPDATE; only the state-machine columns
        // are writable, so AmountArs / ProviderPaymentId / IdempotencyKey / StoreId / charge id
        // cannot be changed after insert by a bug or SQL abuse in the API path.
        await using var app = await OpenAsAppLoginAsync();

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"SubscriptionChargeRefundAttempts\";") >= 0);

        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."SubscriptionChargeRefundAttempts"', 'UPDATE');"""));
        foreach (var col in new[] { "Status", "MpRefundId", "ErrorCode", "UpdatedAt", "RequestedAt", "SettledAt", "FailureCount" })
        {
            Assert.True(await ScalarAsync<bool>(app,
                $"""SELECT has_column_privilege(current_user, 'public."SubscriptionChargeRefundAttempts"', '{col}', 'UPDATE');"""),
                $"expected UPDATE grant on {col}");
        }
        foreach (var col in new[]
                 {
                     "Id", "StoreId", "SubscriptionChargeId", "CancellationRequestId",
                     "ProviderPaymentId", "IdempotencyKey", "AmountArs", "CreatedAt",
                 })
        {
            Assert.False(await ScalarAsync<bool>(app,
                $"""SELECT has_column_privilege(current_user, 'public."SubscriptionChargeRefundAttempts"', '{col}', 'UPDATE');"""),
                $"UPDATE must be denied on {col}");
        }

        // Column-privilege enforcement: a money/identity rewrite is rejected before any row is read.
        await AssertDeniedAsync(app, """UPDATE "SubscriptionChargeRefundAttempts" SET "AmountArs" = "AmountArs" WHERE false;""");
        await AssertDeniedAsync(app, """UPDATE "SubscriptionChargeRefundAttempts" SET "IdempotencyKey" = "IdempotencyKey" WHERE false;""");
        await AssertDeniedAsync(app, """UPDATE "SubscriptionChargeRefundAttempts" SET "ProviderPaymentId" = "ProviderPaymentId" WHERE false;""");
        await AssertDeniedAsync(app, """UPDATE "SubscriptionChargeRefundAttempts" SET "StoreId" = "StoreId" WHERE false;""");

        // The legal state-machine path stays writable (no rows matched).
        await ExecAsync(app, """UPDATE "SubscriptionChargeRefundAttempts" SET "Status" = "Status", "UpdatedAt" = "UpdatedAt" WHERE false;""");

        // DELETE/TRUNCATE remain revoked.
        await AssertDeniedAsync(app, """DELETE FROM "SubscriptionChargeRefundAttempts" WHERE false;""");
        await AssertDeniedAsync(app, "TRUNCATE \"SubscriptionChargeRefundAttempts\";");
    }

    [Fact]
    public async Task AppLogin_CannotUpdateMoneyCriticalColumns_OnSubscriptionCharges()
    {
        // #1219 follow-up: the money-path ledger is column-scoped. Only the refund/NC flags and the
        // row timestamp are writable; money/identity/status columns are denied.
        await using var app = await OpenAsAppLoginAsync();

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"SubscriptionCharges\";") >= 0);

        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."SubscriptionCharges"', 'UPDATE');"""));
        foreach (var col in new[] { "RefundPending", "NcPending", "UpdatedAt" })
        {
            Assert.True(await ScalarAsync<bool>(app,
                $"""SELECT has_column_privilege(current_user, 'public."SubscriptionCharges"', '{col}', 'UPDATE');"""),
                $"expected UPDATE grant on {col}");
        }
        foreach (var col in new[]
                 {
                     "Id", "StoreId", "StoreSubscriptionId", "PlanId", "AmountArs", "Currency",
                     "ProviderPaymentId", "Status", "Gmv90Ars", "WindowStart", "WindowEnd", "CreatedAt",
                 })
        {
            Assert.False(await ScalarAsync<bool>(app,
                $"""SELECT has_column_privilege(current_user, 'public."SubscriptionCharges"', '{col}', 'UPDATE');"""),
                $"UPDATE must be denied on {col}");
        }

        await AssertDeniedAsync(app, """UPDATE "SubscriptionCharges" SET "AmountArs" = "AmountArs" WHERE false;""");
        await AssertDeniedAsync(app, """UPDATE "SubscriptionCharges" SET "Status" = "Status" WHERE false;""");
        await AssertDeniedAsync(app, """DELETE FROM "SubscriptionCharges" WHERE false;""");
        await AssertDeniedAsync(app, "TRUNCATE \"SubscriptionCharges\";");
        // Legal state-machine path stays writable (no rows matched).
        await ExecAsync(app,
            """UPDATE "SubscriptionCharges" SET "RefundPending" = "RefundPending", "NcPending" = "NcPending", "UpdatedAt" = "UpdatedAt" WHERE false;""");
    }

    [Fact]
    public async Task OwnershipCheck_Fails_WhenTableLevelUpdateGranted_OnSubscriptionCharges()
    {
        // #1219 follow-up: the drift gate must fail closed if table-level UPDATE is re-granted.
        await EnsureAppLoginAsync();
        var script = CheckAppRoleAdminMembershipTests.StripPsqlPreamble(await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql")));
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecCheckAppRoleAsync(owner, script);
        try
        {
            await ExecAsync(owner, """GRANT UPDATE ON TABLE public."SubscriptionCharges" TO arggon_app;""");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains("has table-level UPDATE on SubscriptionCharges", ex.MessageText, StringComparison.Ordinal);
        }
        finally
        {
            await ExecAsync(owner, """REVOKE UPDATE ON TABLE public."SubscriptionCharges" FROM arggon_app;""");
            await ExecAsync(owner, """GRANT UPDATE ("RefundPending", "NcPending", "UpdatedAt") ON TABLE public."SubscriptionCharges" TO arggon_app;""");
        }
    }

    [Fact]
    public async Task OwnershipCheck_Fails_WhenDeniedChargeColumnUpdateGranted()
    {
        // #1219 follow-up: fail-closed allowlist — any future column granted UPDATE must fail the gate.
        await EnsureAppLoginAsync();
        var script = CheckAppRoleAdminMembershipTests.StripPsqlPreamble(await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql")));
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecCheckAppRoleAsync(owner, script);
        try
        {
            await ExecAsync(owner, """GRANT UPDATE ("AmountArs") ON TABLE public."SubscriptionCharges" TO arggon_app;""");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains("has UPDATE on SubscriptionCharges.AmountArs", ex.MessageText, StringComparison.Ordinal);
        }
        finally
        {
            await ExecAsync(owner, """REVOKE UPDATE ("AmountArs") ON TABLE public."SubscriptionCharges" FROM arggon_app;""");
        }
    }

    [Fact]
    public async Task OwnershipCheck_Fails_WhenMoneyPathTriggerDisabled()
    {
        // #1219 follow-up: a dropped/disabled freeze or insert guard must fail the drift gate.
        await EnsureAppLoginAsync();
        var script = CheckAppRoleAdminMembershipTests.StripPsqlPreamble(await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql")));
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecCheckAppRoleAsync(owner, script);
        try
        {
            await ExecAsync(owner, """ALTER TABLE public."SubscriptionCharges" DISABLE TRIGGER trg_subscription_charge_freeze_columns;""");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains("trg_subscription_charge_freeze_columns", ex.MessageText, StringComparison.Ordinal);
            Assert.Contains("missing, disabled, or mis-bound", ex.MessageText, StringComparison.Ordinal);
        }
        finally
        {
            await ExecAsync(owner, """ALTER TABLE public."SubscriptionCharges" ENABLE TRIGGER trg_subscription_charge_freeze_columns;""");
        }
    }

    [Fact]
    public async Task AppLogin_BillingTables_PlansSelectOnly_AndNoDeleteOnLedger()
    {
        // Data N4 / S1: plans SELECT-only; subscriptions/charges/hooks SIU (no DELETE).
        await using var app = await OpenAsAppLoginAsync();

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"SubscriptionPlans\";") >= 0);
        await AssertDeniedAsync(app, "INSERT INTO \"SubscriptionPlans\" SELECT * FROM \"SubscriptionPlans\" WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"SubscriptionPlans\" SET \"DisplayName\" = \"DisplayName\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionPlans\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"StoreSubscriptions\";") >= 0);
        await AssertDeniedAsync(app, "DELETE FROM \"StoreSubscriptions\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionCharges\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionInvoiceHooks\" WHERE false;");

        // #974 design §9.6: issuer SELECT-only; invoice/NC no DELETE.
        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"PlatformFiscalIssuers\";") >= 0);
        await AssertDeniedAsync(app, "INSERT INTO \"PlatformFiscalIssuers\" SELECT * FROM \"PlatformFiscalIssuers\" WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"PlatformFiscalIssuers\" SET \"Code\" = \"Code\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"PlatformFiscalIssuers\" WHERE false;");
        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"PlatformSubscriptionInvoices\";") >= 0);
        await AssertDeniedAsync(app, "DELETE FROM \"PlatformSubscriptionInvoices\" WHERE false;");
        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"PlatformSubscriptionCreditNotes\";") >= 0);
        await AssertDeniedAsync(app, "DELETE FROM \"PlatformSubscriptionCreditNotes\" WHERE false;");

        // Security P3: explicit TRUNCATE AssertDenied for the three #974 tables.
        await AssertDeniedAsync(app, "TRUNCATE \"PlatformFiscalIssuers\";");
        await AssertDeniedAsync(app, "TRUNCATE \"PlatformSubscriptionInvoices\";");
        await AssertDeniedAsync(app, "TRUNCATE \"PlatformSubscriptionCreditNotes\";");

        // Reviewer M1 / Security P2: CAE/QR + immutable identity column UPDATE denied.
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'Cae', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'QrJson', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'Id', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'StoreId', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'SubscriptionChargeId', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'AuthorizedPaymentId', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'IssuerId', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'SubscriptionInvoiceHookId', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionCreditNotes"', 'Cae', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionCreditNotes"', 'QrUrl', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionCreditNotes"', 'Id', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionCreditNotes"', 'StoreId', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionCreditNotes"', 'OriginalInvoiceId', 'UPDATE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionCreditNotes"', 'IssuerId', 'UPDATE');"""));

        // Security P3: consult columns positively UPDATEable for FECompConsultar worker path.
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'LastConsultedAt', 'UPDATE');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionInvoices"', 'LastConsultResponseXml', 'UPDATE');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionCreditNotes"', 'LastConsultedAt', 'UPDATE');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_column_privilege(current_user, 'public."PlatformSubscriptionCreditNotes"', 'LastConsultResponseXml', 'UPDATE');"""));

        // #974 M1: attempt audit append-only.
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."PlatformSubscriptionInvoiceAttempts"', 'SELECT');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."PlatformSubscriptionInvoiceAttempts"', 'INSERT');"""));
        await AssertDeniedAsync(app, "UPDATE \"PlatformSubscriptionInvoiceAttempts\" SET \"ReasonCode\" = \"ReasonCode\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"PlatformSubscriptionInvoiceAttempts\" WHERE false;");
        await AssertDeniedAsync(app, "TRUNCATE \"PlatformSubscriptionInvoiceAttempts\";");
        await AssertDeniedAsync(app, "UPDATE \"MonotributoTripwireAudits\" SET \"Track\" = \"Track\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"MonotributoTripwireAudits\" WHERE false;");
        await AssertDeniedAsync(app, "TRUNCATE \"MonotributoTripwireAudits\";");
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer)'::regprocedure, 'EXECUTE');"));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."PlatformSubscriptionCreditNoteAttempts"', 'SELECT');"""));
        Assert.True(await ScalarAsync<bool>(app,
            """SELECT has_table_privilege(current_user, 'public."PlatformSubscriptionCreditNoteAttempts"', 'INSERT');"""));
        await AssertDeniedAsync(app, "UPDATE \"PlatformSubscriptionCreditNoteAttempts\" SET \"ReasonCode\" = \"ReasonCode\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"PlatformSubscriptionCreditNoteAttempts\" WHERE false;");
        await AssertDeniedAsync(app, "TRUNCATE \"PlatformSubscriptionCreditNoteAttempts\";");
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer)'::regprocedure, 'EXECUTE');"));
        Assert.True(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)'::regprocedure, 'EXECUTE');"));
        Assert.True(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)'::regprocedure, 'EXECUTE');"));
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege('public', 'public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)'::regprocedure, 'EXECUTE');"));
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege('public', 'public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)'::regprocedure, 'EXECUTE');"));
    }

    [Fact]
    public async Task TableCreatedByLaterMigration_GivesAppSelectInsert_NotUpdateDelete()
    {
        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();
            await ExecAsync(owner, "CREATE TABLE IF NOT EXISTS later_table_853 (id int GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, v text);");
        }

        await using var app = await OpenAsAppLoginAsync();
        await ExecAsync(app, "INSERT INTO later_table_853 (v) VALUES ('a');");
        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM later_table_853;") >= 1);
        await AssertDeniedAsync(app, "UPDATE later_table_853 SET v = 'b';");
        await AssertDeniedAsync(app, "DELETE FROM later_table_853;");
    }

    [Fact]
    public async Task OwnershipCheck_Fails_WhenPublicHasCreateOnSchemaPublic()
    {
        // #1197: Architect H10 continuous check — PUBLIC CREATE on schema public must fail.
        await EnsureAppLoginAsync();
        var script = CheckAppRoleAdminMembershipTests.StripPsqlPreamble(await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql")));
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecCheckAppRoleAsync(owner, script);
        try
        {
            await ExecAsync(owner, "GRANT CREATE ON SCHEMA public TO PUBLIC;");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains("PUBLIC must not have CREATE on schema public", ex.MessageText, StringComparison.Ordinal);
        }
        finally
        {
            await ExecAsync(owner, "REVOKE CREATE ON SCHEMA public FROM PUBLIC;");
        }
    }

    [Fact]
    public async Task OwnershipCheck_Fails_WhenSentAtUpdateGranted_OnReintroducedColumn()
    {
        // #1197 Security P3: if SentAt is ever re-added, arggon_app must not UPDATE it.
        await EnsureAppLoginAsync();
        var script = CheckAppRoleAdminMembershipTests.StripPsqlPreamble(await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql")));
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecCheckAppRoleAsync(owner, script);
        try
        {
            await ExecAsync(owner, """
                ALTER TABLE public."SubscriptionConstancias"
                    ADD COLUMN IF NOT EXISTS "SentAt" timestamp with time zone NULL;
                REVOKE UPDATE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                GRANT UPDATE ("RetainUntil", "LegalHold", "SentAt")
                    ON TABLE public."SubscriptionConstancias" TO arggon_app;
                """);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains("arggon_app must not UPDATE SubscriptionConstancias.SentAt", ex.MessageText, StringComparison.Ordinal);
        }
        finally
        {
            await ExecAsync(owner, """
                REVOKE UPDATE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                GRANT UPDATE ("RetainUntil", "LegalHold")
                    ON TABLE public."SubscriptionConstancias" TO arggon_app;
                ALTER TABLE public."SubscriptionConstancias" DROP COLUMN IF EXISTS "SentAt";
                """);
        }
    }

    [Fact]
    public async Task AppLogin_SentAtColumnAbsent_OrUpdateDenied()
    {
        // #1197: SentAt is dropped; if a future migration reintroduces it, UPDATE stays denied.
        await using var app = await OpenAsAppLoginAsync();
        var exists = await ScalarAsync<bool>(app, """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.columns
                WHERE table_schema = 'public'
                  AND table_name = 'SubscriptionConstancias'
                  AND column_name = 'SentAt');
            """);
        if (exists)
        {
            Assert.False(await ScalarAsync<bool>(app,
                """SELECT has_column_privilege(current_user, 'public."SubscriptionConstancias"', 'SentAt', 'UPDATE');"""));
        }
        else
        {
            Assert.False(exists);
        }
    }

    [Fact]
    public async Task OwnershipCheck_Passes_ForNonOwnerLogin_AndFails_WhenLoginIsInOwnerRole()
    {
        var login = await EnsureAppLoginAsync();
        var script = CheckAppRoleAdminMembershipTests.StripPsqlPreamble(await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql")));

        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecCheckAppRoleAsync(owner, script);

        var tableOwner = await ScalarAsync<string>(owner, "SELECT pg_get_userbyid(relowner)::text FROM pg_class WHERE relname = 'Stores';");
        var elevated = login + "_owner";
        await ExecAsync(owner, $"DROP ROLE IF EXISTS {elevated}; CREATE ROLE {elevated} LOGIN IN ROLE arggon_app;");
        try
        {
            await ExecAsync(owner, $"GRANT \"{tableOwner}\" TO {elevated};");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains("app role check failed", ex.MessageText);
            Assert.Contains(elevated, ex.MessageText);
        }
        finally
        {
            await ExecAsync(owner, $"DROP OWNED BY {elevated}; DROP ROLE {elevated};");
        }
    }

    [Theory]
    [InlineData("create", "GRANT CREATE ON SCHEMA public TO {0};", "REVOKE CREATE ON SCHEMA public FROM {0};", "has CREATE on schema public")]
    [InlineData("wad", "GRANT pg_write_all_data TO {0};", "", "is a member of pg_write_all_data")]
    [InlineData("rad", "GRANT pg_read_all_data TO {0};", "", "is a member of pg_read_all_data")]
    [InlineData("exe", "CREATE ROLE {0}_mid NOLOGIN IN ROLE pg_execute_server_program; GRANT {0}_mid TO {0};", "DROP ROLE IF EXISTS {0}_mid;", "is a member of pg_execute_server_program")]
    [InlineData("rsf", "GRANT pg_read_server_files TO {0};", "", "is a member of pg_read_server_files")]
    [InlineData("wsf", "GRANT pg_write_server_files TO {0};", "", "is a member of pg_write_server_files")]
    [InlineData("sdf", "CREATE FUNCTION public.secdef_853() RETURNS int LANGUAGE sql SECURITY DEFINER AS 'SELECT 1';", "DROP FUNCTION IF EXISTS public.secdef_853();", "SECURITY DEFINER function public.secdef_853")]
    [InlineData("trn", "GRANT TRUNCATE ON \"Stores\" TO {0};", "", "has TRUNCATE on Stores")]
    [InlineData("all", "GRANT ALL ON \"Stores\" TO {0};", "", "has TRUNCATE on Stores")]
    [InlineData("oah", "GRANT UPDATE ON \"OrderAttentionHistory\" TO {0};", "", "has UPDATE on append-only OrderAttentionHistory")]
    [InlineData("scdu", "GRANT UPDATE ON \"SubscriptionConstanciaDeliveries\" TO {0};", "", "has UPDATE on append-only SubscriptionConstanciaDeliveries")]
    [InlineData("scdd", "GRANT DELETE ON \"SubscriptionConstanciaDeliveries\" TO {0};", "", "has DELETE on append-only SubscriptionConstanciaDeliveries")]
    [InlineData("scdt", "GRANT TRUNCATE ON \"SubscriptionConstanciaDeliveries\" TO {0};", "", "has TRUNCATE on append-only SubscriptionConstanciaDeliveries")]
    [InlineData("esru", "GRANT UPDATE ON \"EmailSendRecords\" TO {0};", "", "has UPDATE on append-only EmailSendRecords")]
    [InlineData("esrd", "GRANT DELETE ON \"EmailSendRecords\" TO {0};", "", "has DELETE on append-only EmailSendRecords")]
    [InlineData("esrt", "GRANT TRUNCATE ON \"EmailSendRecords\" TO {0};", "", "has TRUNCATE on append-only EmailSendRecords")]
    [InlineData("scu", "GRANT UPDATE ON TABLE public.\"SubscriptionConstancias\" TO arggon_app;", "REVOKE UPDATE ON TABLE public.\"SubscriptionConstancias\" FROM arggon_app; GRANT UPDATE (\"RetainUntil\", \"LegalHold\") ON TABLE public.\"SubscriptionConstancias\" TO arggon_app;", "must not have table-level UPDATE on SubscriptionConstancias")]
    [InlineData("oad", "GRANT DELETE ON \"OrderAttentionHistory\" TO {0};", "", "has DELETE on append-only OrderAttentionHistory")]
    [InlineData("maa", "GRANT UPDATE ON \"MerchantAgreementAcceptances\" TO {0};", "", "has UPDATE on append-only MerchantAgreementAcceptances")]
    [InlineData("mad", "GRANT DELETE ON \"MerchantAgreementAcceptances\" TO {0};", "", "has DELETE on append-only MerchantAgreementAcceptances")]
    [InlineData("mdu", "GRANT UPDATE ON \"MerchantAgreementDocuments\" TO {0};", "", "has UPDATE on append-only MerchantAgreementDocuments")]
    [InlineData("mdd", "GRANT DELETE ON \"MerchantAgreementDocuments\" TO {0};", "", "has DELETE on append-only MerchantAgreementDocuments")]
    [InlineData("facu", "GRANT UPDATE ON \"FiscalArchiveBillingCharges\" TO {0};", "", "has UPDATE on append-only FiscalArchiveBillingCharges")]
    [InlineData("facd", "GRANT DELETE ON \"FiscalArchiveBillingCharges\" TO {0};", "", "has DELETE on append-only FiscalArchiveBillingCharges")]
    [InlineData("faeu", "GRANT UPDATE ON \"FiscalArchiveBillingEvents\" TO {0};", "", "has UPDATE on append-only FiscalArchiveBillingEvents")]
    [InlineData("faed", "GRANT DELETE ON \"FiscalArchiveBillingEvents\" TO {0};", "", "has DELETE on append-only FiscalArchiveBillingEvents")]
    [InlineData("fampu", "GRANT UPDATE ON \"FiscalArchiveMpPayments\" TO {0};", "", "has UPDATE on append-only FiscalArchiveMpPayments")]
    [InlineData("fampd", "GRANT DELETE ON \"FiscalArchiveMpPayments\" TO {0};", "", "has DELETE on append-only FiscalArchiveMpPayments")]
    [InlineData("lheu", "GRANT UPDATE ON \"StoreLegalHoldEvents\" TO {0};", "", "has UPDATE on append-only StoreLegalHoldEvents")]
    [InlineData("lhed", "GRANT DELETE ON \"StoreLegalHoldEvents\" TO {0};", "", "has DELETE on append-only StoreLegalHoldEvents")]
    [InlineData("purged", "GRANT DELETE ON \"StoreOperationalPurgeStates\" TO {0};", "", "has DELETE on append-only StoreOperationalPurgeStates")]
    [InlineData("opau", "GRANT UPDATE ON \"OperationalPurgeStepAudits\" TO {0};", "", "has UPDATE on append-only OperationalPurgeStepAudits")]
    [InlineData("opad", "GRANT DELETE ON \"OperationalPurgeStepAudits\" TO {0};", "", "has DELETE on append-only OperationalPurgeStepAudits")]
    [InlineData("pau", "GRANT UPDATE ON \"PlatformAudits\" TO {0};", "", "has UPDATE on append-only PlatformAudits")]
    [InlineData("pad", "GRANT DELETE ON \"PlatformAudits\" TO {0};", "", "has DELETE on append-only PlatformAudits")]
    [InlineData("psiau", "GRANT UPDATE ON \"PlatformSubscriptionInvoiceAttempts\" TO {0};", "", "has UPDATE on append-only PlatformSubscriptionInvoiceAttempts")]
    [InlineData("psiad", "GRANT DELETE ON \"PlatformSubscriptionInvoiceAttempts\" TO {0};", "", "has DELETE on append-only PlatformSubscriptionInvoiceAttempts")]
    [InlineData("psiat", "GRANT TRUNCATE ON \"PlatformSubscriptionInvoiceAttempts\" TO {0};", "", "has TRUNCATE on PlatformSubscriptionInvoiceAttempts")]
    [InlineData("mtau", "GRANT UPDATE ON \"MonotributoTripwireAudits\" TO {0};", "", "has UPDATE on append-only MonotributoTripwireAudits")]
    [InlineData("mtad", "GRANT DELETE ON \"MonotributoTripwireAudits\" TO {0};", "", "has DELETE on append-only MonotributoTripwireAudits")]
    [InlineData("mtat", "GRANT TRUNCATE ON \"MonotributoTripwireAudits\" TO {0};", "", "has TRUNCATE on MonotributoTripwireAudits")]
    [InlineData("pscnau", "GRANT UPDATE ON \"PlatformSubscriptionCreditNoteAttempts\" TO {0};", "", "has UPDATE on append-only PlatformSubscriptionCreditNoteAttempts")]
    [InlineData("pscnad", "GRANT DELETE ON \"PlatformSubscriptionCreditNoteAttempts\" TO {0};", "", "has DELETE on append-only PlatformSubscriptionCreditNoteAttempts")]
    [InlineData("pscnat", "GRANT TRUNCATE ON \"PlatformSubscriptionCreditNoteAttempts\" TO {0};", "", "has TRUNCATE on PlatformSubscriptionCreditNoteAttempts")]
    [InlineData("pfii", "GRANT INSERT ON \"PlatformFiscalIssuers\" TO {0};", "", "has INSERT on append-only PlatformFiscalIssuers")]
    [InlineData("pfiu", "GRANT UPDATE ON \"PlatformFiscalIssuers\" TO {0};", "", "has UPDATE on append-only PlatformFiscalIssuers")]
    [InlineData("pfid", "GRANT DELETE ON \"PlatformFiscalIssuers\" TO {0};", "", "has DELETE on append-only PlatformFiscalIssuers")]
    [InlineData("psid", "GRANT DELETE ON \"PlatformSubscriptionInvoices\" TO {0};", "", "has DELETE on append-only PlatformSubscriptionInvoices")]
    [InlineData("psnd", "GRANT DELETE ON \"PlatformSubscriptionCreditNotes\" TO {0};", "", "has DELETE on append-only PlatformSubscriptionCreditNotes")]
    [InlineData("pfit", "GRANT TRUNCATE ON \"PlatformFiscalIssuers\" TO {0};", "", "has TRUNCATE on PlatformFiscalIssuers")]
    [InlineData("psit", "GRANT TRUNCATE ON \"PlatformSubscriptionInvoices\" TO {0};", "", "has TRUNCATE on PlatformSubscriptionInvoices")]
    [InlineData("psnt", "GRANT TRUNCATE ON \"PlatformSubscriptionCreditNotes\" TO {0};", "", "has TRUNCATE on PlatformSubscriptionCreditNotes")]
    [InlineData("opazi", "GRANT INSERT ON \"OperationalPurgeAuthorizations\" TO {0};", "", "has INSERT on append-only OperationalPurgeAuthorizations")]
    [InlineData("opazd", "GRANT DELETE ON \"OperationalPurgeAuthorizations\" TO {0};", "", "has DELETE on append-only OperationalPurgeAuthorizations")]
    [InlineData("efh", "GRANT INSERT ON \"__EFMigrationsHistory\" TO {0};", "", "has INSERT on append-only __EFMigrationsHistory")]
    [InlineData("dtb", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE ALL ON TABLES FROM arggon_app;", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT SELECT, INSERT ON TABLES TO arggon_app;", "default privileges for arggon_app on tables in public")]
    [InlineData("dsq", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE ALL ON SEQUENCES FROM arggon_app;", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO arggon_app;", "default privileges for arggon_app on sequences in public")]
    [InlineData("dup", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT UPDATE ON TABLES TO arggon_app;", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE UPDATE ON TABLES FROM arggon_app;", "default privileges give arggon_app UPDATE on new tables")]
    public async Task OwnershipCheck_Fails_OnSecurityP3Violations(string tag, string setup, string cleanup, string expected)
    {
        await EnsureAppLoginAsync();
        var script = CheckAppRoleAdminMembershipTests.StripPsqlPreamble(await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql")));
        var login = "p3_" + tag + "_853";

        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        // A walked arggon_app member that gains no privileges through it (inherit=f, set=f), so the
        // strict DEFINER EXECUTE rule (#1290) passes the baseline with only the app login named.
        await ExecAsync(owner, $"DROP ROLE IF EXISTS {login}; CREATE ROLE {login} LOGIN; GRANT arggon_app TO {login} WITH INHERIT FALSE, SET FALSE;");
        try
        {
            await ExecCheckAppRoleAsync(owner, script);
            await ExecAsync(owner, string.Format(setup, login));
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains(expected, ex.MessageText);
        }
        finally
        {
            if (cleanup.Length > 0)
            {
                await ExecAsync(owner, string.Format(cleanup, login));
            }

            await ExecAsync(owner, $"DROP OWNED BY {login}; DROP ROLE {login};");
            await ExecAsync(owner, $"DROP ROLE IF EXISTS {login}_mid;");
        }
    }

    [Fact]
    public async Task AppLogin_RunsEfQueries()
    {
        await using var app = await OpenAsAppLoginAsync();
        var options = new DbContextOptionsBuilder<ArggonStores.Infrastructure.Data.PosDbContext>()
            .UseNpgsql(app.ConnectionString + ";Password=" + AppPassword)
            .Options;
        await using var context = new ArggonStores.Infrastructure.Data.PosDbContext(options);
        Assert.True(await context.Stores.CountAsync() >= 0);
        Assert.True(await context.WebhookEvents.CountAsync() >= 0);
    }

    [Fact]
    public async Task Owner_DirectInsert_ViolatingExpiryCheck_IsRejected()
    {
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        // Ensure a store exists for the FK.
        var storeCount = await ScalarAsync<long>(owner, """SELECT count(*) FROM "Stores";""");
        Guid storeId;
        if (storeCount == 0)
        {
            storeId = Guid.Parse("a1111111-1111-1111-1111-111111111111");
            await ExecAsync(owner, $"""
                INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
                VALUES ('{storeId}', 'check-store', 'x', 'check-store-{storeId:N}', true, now(), now());
                """);
        }
        else
        {
            storeId = await ScalarAsync<Guid>(owner, """SELECT "Id" FROM "Stores" LIMIT 1;""");
        }

        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, $"""
            INSERT INTO "OperationalPurgeAuthorizations"
                ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason")
            VALUES (
                gen_random_uuid(),
                '{storeId}',
                gen_random_uuid(),
                now(),
                now() + interval '10 years',
                'forged-long-expiry');
            """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    [Fact]
    public async Task Owner_DirectInsert_ViolatingReasonLengthCheck_IsRejected()
    {
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        var storeCount = await ScalarAsync<long>(owner, """SELECT count(*) FROM "Stores";""");
        Guid storeId;
        if (storeCount == 0)
        {
            storeId = Guid.Parse("a1111111-1111-1111-1111-111111111112");
            await ExecAsync(owner, $"""
                INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
                VALUES ('{storeId}', 'check-store-2', 'x', 'check-store-{storeId:N}', true, now(), now());
                """);
        }
        else
        {
            storeId = await ScalarAsync<Guid>(owner, """SELECT "Id" FROM "Stores" LIMIT 1;""");
        }

        var longReason = new string('x', 129);
        // varchar(128) may reject before CHECK; either length/string_data or check_violation is fine.
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, $"""
            INSERT INTO "OperationalPurgeAuthorizations"
                ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason")
            VALUES (
                gen_random_uuid(),
                '{storeId}',
                gen_random_uuid(),
                now(),
                now() + interval '24 hours',
                '{longReason}');
            """));
        Assert.True(
            ex.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.StringDataRightTruncation,
            $"Expected check or truncation, got {ex.SqlState}");
    }

    [Fact]
    public async Task AppLogin_MintFunction_Always24hAndAudit_RejectsLongReason()
    {
        // Need a store for FK / existence check.
        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();
            var existing = await ScalarAsync<long>(owner, """SELECT count(*) FROM "Stores";""");
            if (existing == 0)
            {
                await ExecAsync(owner, """
                    INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
                    VALUES ('a1111111-1111-1111-1111-111111111111', 'mint-fn-store', 'x', 'mint-fn-store', true, now(), now());
                    """);
            }
        }

        await using var app = await OpenAsAppLoginAsync();
        var storeId = await ScalarAsync<Guid>(app, """SELECT "Id" FROM "Stores" LIMIT 1;""");
        var actorOid = "cccccccc-cccc-cccc-cccc-cccccccccccc";
        var actorTid = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";

        // H1: missing store GUC rejected (autocommit).
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(app, $"""
                SELECT * FROM public.purge_authorization_mint(
                    '{storeId}', 'ops-ack', '{actorOid}', '{actorTid}',
                    NULL, NULL, NULL, gen_random_uuid());
                """));
            Assert.Equal("22023", ex.SqlState);
            Assert.Contains("Store context", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }

        // H1: mismatched store GUC rejected.
        await using (var tx = await app.BeginTransactionAsync())
        {
            var other = Guid.Parse("a2222222-2222-2222-2222-222222222222");
            await ExecAsync(app, $"""SELECT set_config('app.store_id', '{other}', true);""");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(app, $"""
                SELECT * FROM public.purge_authorization_mint(
                    '{storeId}', 'ops-ack', '{actorOid}', '{actorTid}',
                    NULL, NULL, NULL, gen_random_uuid());
                """));
            Assert.Equal("22023", ex.SqlState);
            Assert.Contains("mismatch", ex.MessageText, StringComparison.OrdinalIgnoreCase);
            await tx.RollbackAsync();
        }

        // Long reason rejected (own transaction).
        await using (var tx = await app.BeginTransactionAsync())
        {
            await ExecAsync(app, $"""SELECT set_config('app.store_id', '{storeId}', true);""");
            var longReason = new string('y', 129);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(app, $"""
                SELECT * FROM public.purge_authorization_mint(
                    '{storeId}', '{longReason}', '{actorOid}', '{actorTid}',
                    NULL, NULL, NULL, gen_random_uuid());
                """));
            Assert.Equal("22023", ex.SqlState);
            await tx.RollbackAsync();
        }

        // Happy path.
        await using (var tx = await app.BeginTransactionAsync())
        {
            await ExecAsync(app, $"""SELECT set_config('app.store_id', '{storeId}', true);""");
            await using (var cmd = new NpgsqlCommand("""
                SELECT "AuthorizationId", "AuditId", "ApprovedAt", "ExpiresAt", "ApprovedBy"
                FROM public.purge_authorization_mint(
                    @storeId, @reason, @oid, @tid, @authTime, @amr, @acrs, @corr)
                """, app, (NpgsqlTransaction)tx))
            {
                cmd.Parameters.AddWithValue("storeId", storeId);
                cmd.Parameters.AddWithValue("reason", "ops-ack");
                cmd.Parameters.AddWithValue("oid", actorOid);
                cmd.Parameters.AddWithValue("tid", actorTid);
                cmd.Parameters.AddWithValue("authTime", (long)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                cmd.Parameters.AddWithValue("amr", "mfa");
                cmd.Parameters.AddWithValue("acrs", DBNull.Value);
                cmd.Parameters.AddWithValue("corr", Guid.NewGuid());
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                var authId = reader.GetGuid(0);
                var auditId = reader.GetGuid(1);
                var approvedAt = reader.GetDateTime(2);
                var expiresAt = reader.GetDateTime(3);
                Assert.Equal(approvedAt.AddHours(24), expiresAt);
                Assert.Equal(Guid.Parse(actorOid), reader.GetGuid(4));
                await reader.DisposeAsync();

                Assert.Equal(1, await ScalarAsync<long>(app,
                    $"""SELECT count(*) FROM "OperationalPurgeAuthorizations" WHERE "Id" = '{authId}';"""));
                Assert.Equal(1, await ScalarAsync<long>(app,
                    $"""SELECT count(*) FROM "PlatformAudits" WHERE "Id" = '{auditId}' AND "Action" = 'retention.operational-purge.authorize';"""));
            }
            await tx.CommitAsync();
        }
    }

    [Fact]
    public async Task DefinerOwner_Superuser_Fails_OutsideCi_AndSuperuserSessionRefusedWithoutCi()
    {
        // #1196: arggon.check_ci=1 is the only exemption. Superuser session without it fails loudly.
        var script = CheckAppRoleAdminMembershipTests.StripPsqlPreamble(await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql")));
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();

        await ExecAsync(owner, "DROP ROLE IF EXISTS check_1196_nonsuper; CREATE ROLE check_1196_nonsuper NOLOGIN;");
        try
        {
            await DisableCheckAppRoleCiAsync(owner);
            var refuse = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains("refuse to run as superuser outside CI", refuse.MessageText, StringComparison.Ordinal);

            await ExecCheckAppRoleAsync(owner, script);

            await DisableCheckAppRoleCiAsync(owner);
            await ExecAsync(owner, "SET ROLE check_1196_nonsuper;");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains("is a superuser (forbidden outside CI)", ex.MessageText, StringComparison.Ordinal);
        }
        finally
        {
            await ExecAsync(owner, "RESET ROLE;");
            await EnableCheckAppRoleCiAsync(owner);
            await ExecAsync(owner, "DROP ROLE IF EXISTS check_1196_nonsuper;");
        }
    }

    [Fact]
    public async Task OwnerPinPreflight_Fails_WhenAttemptGrantsLackSelectOrUpdate()
    {
        // #1196 QA MEDIUM: DELETE alone is not enough (purge needs SELECT + UPDATE + DELETE).
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();

        const string pinSql =
            """
            DO $owner$
            DECLARE
                v_owner name;
                v_owner_oid oid;
                v_ok boolean;
                v_mint regprocedure;
            BEGIN
                v_mint := to_regprocedure(
                    'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)');
                IF v_mint IS NULL OR NOT (SELECT prosecdef FROM pg_proc WHERE oid = v_mint) THEN
                    RAISE EXCEPTION
                        '#1196: purge_authorization_mint DEFINER owner is missing; refusing silent fallback'
                        USING ERRCODE = 'P0001';
                END IF;
                SELECT pg_get_userbyid(p.proowner), p.proowner
                  INTO v_owner, v_owner_oid
                FROM pg_proc p
                WHERE p.oid = v_mint;

                IF to_regclass('public."PlatformSubscriptionInvoiceAttempts"') IS NOT NULL THEN
                    SELECT (c.relowner = v_owner_oid)
                        OR (
                            has_table_privilege(v_owner, 'public."PlatformSubscriptionInvoiceAttempts"', 'SELECT')
                            AND has_table_privilege(v_owner, 'public."PlatformSubscriptionInvoiceAttempts"', 'UPDATE')
                            AND has_table_privilege(v_owner, 'public."PlatformSubscriptionInvoiceAttempts"', 'DELETE')
                        )
                      INTO v_ok
                    FROM pg_class c
                    WHERE c.oid = 'public."PlatformSubscriptionInvoiceAttempts"'::regclass;

                    IF NOT COALESCE(v_ok, false) THEN
                        RAISE EXCEPTION
                            '#1196: DEFINER owner % lacks SELECT/UPDATE/DELETE on PlatformSubscriptionInvoiceAttempts (would 42501 at runtime)',
                            v_owner
                            USING ERRCODE = '42501';
                    END IF;
                END IF;
            END
            $owner$;
            """;

        await using var tx = await owner.BeginTransactionAsync();
        try
        {
            await ExecAsync(owner,
                """
                DROP ROLE IF EXISTS qa1196_grant_only;
                CREATE ROLE qa1196_grant_only NOLOGIN;
                GRANT DELETE ON TABLE public."PlatformSubscriptionInvoiceAttempts" TO qa1196_grant_only;
                GRANT DELETE ON TABLE public."PlatformSubscriptionCreditNoteAttempts" TO qa1196_grant_only;
                ALTER FUNCTION public.purge_authorization_mint(uuid, text, text, text, bigint, text, text, uuid)
                    OWNER TO qa1196_grant_only;
                """);

            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, pinSql));
            Assert.Equal("42501", ex.SqlState);
            Assert.Contains("SELECT/UPDATE/DELETE", ex.MessageText, StringComparison.Ordinal);
        }
        finally
        {
            await tx.RollbackAsync();
        }
    }

    [Fact]
    public async Task OwnerPinPreflight_Fails_WhenMintMissing_AndIgnoresDecoyOverload()
    {
        // #1196 QA LOW: exact signature; decoy overload must not be chosen.
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();

        await using var tx = await owner.BeginTransactionAsync();
        try
        {
            await ExecAsync(owner,
                """
                CREATE OR REPLACE FUNCTION public.purge_authorization_mint(p_decoy int)
                RETURNS int
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$ BEGIN RETURN p_decoy; END $fn$;
                DROP ROLE IF EXISTS qa1196_decoy_owner;
                CREATE ROLE qa1196_decoy_owner NOLOGIN;
                ALTER FUNCTION public.purge_authorization_mint(int) OWNER TO qa1196_decoy_owner;
                """);

            // Real mint still present → pin uses signature, not the decoy owner.
            await ExecAsync(owner,
                """
                DO $owner$
                DECLARE
                    v_owner name;
                    v_owner_oid oid;
                    v_mint regprocedure;
                BEGIN
                    v_mint := to_regprocedure(
                        'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)');
                    IF v_mint IS NULL OR NOT (SELECT prosecdef FROM pg_proc WHERE oid = v_mint) THEN
                        RAISE EXCEPTION 'missing' USING ERRCODE = 'P0001';
                    END IF;
                    SELECT pg_get_userbyid(p.proowner), p.proowner INTO v_owner, v_owner_oid
                    FROM pg_proc p WHERE p.oid = v_mint;
                    IF v_owner = 'qa1196_decoy_owner' THEN
                        RAISE EXCEPTION 'decoy owner selected';
                    END IF;
                END
                $owner$;
                """);

            await ExecAsync(owner,
                """
                DROP FUNCTION public.purge_authorization_mint(uuid, text, text, text, bigint, text, text, uuid);
                """);

            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner,
                """
                DO $owner$
                DECLARE
                    v_mint regprocedure;
                BEGIN
                    v_mint := to_regprocedure(
                        'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)');
                    IF v_mint IS NULL OR NOT (SELECT prosecdef FROM pg_proc WHERE oid = v_mint) THEN
                        RAISE EXCEPTION
                            '#1196: purge_authorization_mint DEFINER owner is missing; refusing silent fallback'
                            USING ERRCODE = 'P0001';
                    END IF;
                END
                $owner$;
                """));
            Assert.Equal("P0001", ex.SqlState);
            Assert.Contains("missing", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await tx.RollbackAsync();
        }
    }

    [Fact]
    public async Task AppLogin_SeesConstanciaAndAttemptPurgeDefinersOwnedByMint_NotApp()
    {
        // #1196: as arggon_app, confirm release/audit/attempt-purge DEFINERs exist, are not
        // owned by arggon_app, and remain non-executable by the app (flags off).
        await using var app = await OpenAsAppLoginAsync();

        Assert.True(await ScalarAsync<bool>(app, """
            SELECT bool_and(
                       pg_get_userbyid(p.proowner) <> 'arggon_app'
                       AND pg_get_userbyid(p.proowner) = pg_get_userbyid(
                           (SELECT proowner FROM pg_proc
                            WHERE oid = to_regprocedure(
                                'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)'))))
            FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.prosecdef
              AND p.proname IN (
                  'subscription_constancia_release_legal_hold',
                  'subscription_constancia_retention_audit',
                  'platform_subscription_invoice_attempts_purge_expired',
                  'platform_subscription_credit_note_attempts_purge_expired');
            """));

        Assert.False(await ScalarAsync<bool>(app,
            """SELECT has_function_privilege(current_user, 'public.subscription_constancia_release_legal_hold(uuid, text, uuid)', 'EXECUTE');"""));
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer)'::regprocedure, 'EXECUTE');"));
        Assert.False(await ScalarAsync<bool>(app,
            "SELECT has_function_privilege(current_user, 'public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer)'::regprocedure, 'EXECUTE');"));
    }

    [Fact]
    public async Task MintFunction_Owner_IsNotAppRole_AndNologinUnlessSuperuser()
    {
        // Architect M3: owner must be NOLOGIN in prod; bootstrap superusers exempt in check-app-role.
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        Assert.True(await ScalarAsync<bool>(owner, """
            SELECT pg_get_userbyid(p.proowner) <> 'arggon_app'
              AND (NOT r.rolcanlogin OR r.rolsuper)
            FROM pg_proc p
            JOIN pg_roles r ON r.oid = p.proowner
            WHERE p.oid = to_regprocedure(
                'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)');
            """));
    }

    [Fact]
    public async Task Owner_DirectInsert_NonNullConsumedAtOrRunId_IsRejected()
    {
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        var storeCount = await ScalarAsync<long>(owner, """SELECT count(*) FROM "Stores";""");
        Guid storeId;
        if (storeCount == 0)
        {
            storeId = Guid.Parse("a1111111-1111-1111-1111-111111111113");
            await ExecAsync(owner, $"""
                INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
                VALUES ('{storeId}', 'check-store-3', 'x', 'check-store-{storeId:N}', true, now(), now());
                """);
        }
        else
        {
            storeId = await ScalarAsync<Guid>(owner, """SELECT "Id" FROM "Stores" LIMIT 1;""");
        }

        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, $"""
            INSERT INTO "OperationalPurgeAuthorizations"
                ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason", "ConsumedAt", "RunId")
            VALUES (
                gen_random_uuid(),
                '{storeId}',
                gen_random_uuid(),
                now(),
                now() + interval '24 hours',
                'seed-consume',
                now(),
                NULL);
            """));
        Assert.Equal("22023", ex.SqlState);
        Assert.Contains("ConsumedAt", ex.MessageText, StringComparison.Ordinal);

        ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, $"""
            INSERT INTO "OperationalPurgeAuthorizations"
                ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason", "ConsumedAt", "RunId")
            VALUES (
                gen_random_uuid(),
                '{storeId}',
                gen_random_uuid(),
                now(),
                now() + interval '24 hours',
                'seed-runid',
                NULL,
                gen_random_uuid());
            """));
        Assert.Equal("22023", ex.SqlState);
    }

    [Fact]
    public async Task Owner_DirectInsert_ShortTtl_IsRejectedByExact24hCheck()
    {
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        var storeCount = await ScalarAsync<long>(owner, """SELECT count(*) FROM "Stores";""");
        Guid storeId;
        if (storeCount == 0)
        {
            storeId = Guid.Parse("a1111111-1111-1111-1111-111111111114");
            await ExecAsync(owner, $"""
                INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
                VALUES ('{storeId}', 'check-store-4', 'x', 'check-store-{storeId:N}', true, now(), now());
                """);
        }
        else
        {
            storeId = await ScalarAsync<Guid>(owner, """SELECT "Id" FROM "Stores" LIMIT 1;""");
        }

        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, $"""
            INSERT INTO "OperationalPurgeAuthorizations"
                ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason")
            VALUES (
                gen_random_uuid(),
                '{storeId}',
                gen_random_uuid(),
                now(),
                now() + interval '1 hour',
                'short-ttl');
            """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    private const string AppPassword = "app-853-test";

    /// <summary>A login per test database (roles are cluster-wide), member of arggon_app only.</summary>
    private async Task<string> EnsureAppLoginAsync()
    {
        var login = AppLoginName;
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecAsync(owner, $"""
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{login}') THEN
                    CREATE ROLE {login} LOGIN PASSWORD '{AppPassword}' IN ROLE arggon_app;
                END IF;
            EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL;
            END
            $$;
            """);
        return login;
    }

    private async Task<NpgsqlConnection> OpenAsAppLoginAsync()
    {
        var login = await EnsureAppLoginAsync();
        var builder = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString)
        {
            Username = login,
            Password = AppPassword,
            Pooling = false
        };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>#1196: CI exemption for check-app-role when the session is a bootstrap superuser.</summary>
    /// <remarks>Also names this class's app login as the accepted <c>-v app_member_execute</c> role
    /// (#1290): these tests model the post-PR-B shape, where the API login is a direct inheriting
    /// member of arggon_app. The class runs in its own isolated cluster, so no other test class's
    /// arggon_app member logins are visible. The strict rule is covered by CheckAppRoleDefinerExecuteTests.</remarks>
    private async Task EnableCheckAppRoleCiAsync(NpgsqlConnection connection) =>
        await ExecAsync(connection, $"SELECT set_config('arggon.check_ci', '1', false); SELECT set_config('arggon.check_app_member_execute', '{AppLoginName}', false);");

    private string AppLoginName => "app_" + _fixture.DatabaseName[..Math.Min(20, _fixture.DatabaseName.Length)];

    private static async Task DisableCheckAppRoleCiAsync(NpgsqlConnection connection) =>
        await ExecAsync(connection, "SELECT set_config('arggon.check_ci', '', false), set_config('arggon.check_app_member_execute', '', false);");

    private async Task ExecCheckAppRoleAsync(NpgsqlConnection connection, string script)
    {
        await EnableCheckAppRoleCiAsync(connection);
        await ExecAsync(connection, script);
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AssertDeniedAsync(NpgsqlConnection connection, string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (ArggonStores.slnx) not found.");
    }
}
