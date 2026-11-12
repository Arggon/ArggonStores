using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Invoicing.Ops;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>
/// #1266 ops visibility + audited resolution (<c>task-1266-needsreceptor-out-of-window-ops</c>)
/// through the real API on PostgreSQL: flag gating, PlatformAdmin authz + step-up, bounded list,
/// audited re-date / close-as-not-invoiceable, CAS refusals, no fiscal evidence touched, and the
/// claim path out of Status 3 (the worker receives the override).
/// </summary>
public class PlatformInvoiceOpsApiPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<PlatformInvoiceOpsApiPostgreSqlTests>>,
        IAsyncLifetime
{
    private const string TenantId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    private const string Audience = "api://arggonstores-platform-admin-test";
    private const string GroupId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
    private static readonly string Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";
    private static readonly Guid StoreId = Guid.Parse("a1266001-0000-4000-8000-000000000001");
    private static readonly Guid IssuerId = Guid.Parse("a1266002-0000-4000-8000-000000000002");
    private const string ActorOid = "d1266003-0000-4000-8000-000000000003";

    private readonly PostgreSqlDatabaseFixture<PlatformInvoiceOpsApiPostgreSqlTests> _fixture;
    private IntegrationTestFactory _factory = null!;

    public PlatformInvoiceOpsApiPostgreSqlTests(
        PostgreSqlDatabaseFixture<PlatformInvoiceOpsApiPostgreSqlTests> fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        _factory = CreateFactory();
        await _fixture.ResetDatabaseAsync();
        await SeedPlanStoreSubscriptionAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private IntegrationTestFactory CreateFactory(Dictionary<string, string?>? extra = null)
    {
        var config = new Dictionary<string, string?>
        {
            ["PlatformAdmin:Enabled"] = "true",
            ["PlatformAdmin:TenantId"] = TenantId,
            ["PlatformAdmin:Audience"] = Audience,
            ["PlatformAdmin:GroupId"] = GroupId,
            ["PlatformAdmin:Authority"] = Issuer,
            ["PlatformAdmin:ForbiddenAudiences:0"] = "ArggonStores",
            ["PlatformAdmin:AuthenticationContext"] = PlatformAdminAuthDefaults.PlaceholderAuthenticationContext,
            ["PlatformAdmin:AuthFailureLimit"] = "10000",
            ["RateLimiting:PlatformAdminWrite:PermitLimit"] = "10000",
            ["RateLimiting:PlatformAdminWrite:WindowMinutes"] = "15",
            ["Billing:PlatformInvoiceOpsEnabled"] = "true",
            // Issuance stays OFF: the resolution must never issue on its own.
            ["Billing:PlatformInvoicingEnabled"] = "false",
        };
        if (extra is not null)
        {
            foreach (var (k, v) in extra)
                config[k] = v;
        }
        return new IntegrationTestFactory(_fixture.ConnectionString, extraConfig: config);
    }

    private async Task SeedPlanStoreSubscriptionAsync()
    {
        await using var db = _fixture.CreateContext();
        if (!await db.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            db.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0,
                "B0",
                "Emprendedor",
                19999.00m,
                0m,
                1_500_001m,
                isSelfServe: true,
                DateTime.UtcNow));
        }

        var store = new Store(StoreId, "Ops Store", "1 Ops St", null, null, null, null, null, null, "ops-1266", DateTime.UtcNow);
        db.Stores.Add(store);
        db.StoreSubscriptions.Add(StoreSubscription.CreateTrial(StoreId, DateTime.UtcNow, SubscriptionPlan.SeedIds.B0));
        await db.SaveChangesAsync();
    }

    /// <summary>Seeds a NeedsReceptor hook; <paramref name="createdAtUtc"/> is the park basis (old = out-of-window).</summary>
    private async Task<Guid> SeedParkedHookAsync(string paymentId, string code, DateTime? createdAtUtc = null)
    {
        var created = createdAtUtc ?? DateTime.UtcNow;
        await using var db = _fixture.CreateContext();
        var subscription = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        var hook = SubscriptionInvoiceHook.CreatePending(StoreId, subscription.Id, paymentId, 500.00m, created);
        hook.MarkNeedsReceptor(code, created);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        return hook.Id;
    }

    private async Task<Guid> SeedPendingHookAsync(string paymentId)
    {
        await using var db = _fixture.CreateContext();
        var subscription = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        var hook = SubscriptionInvoiceHook.CreatePending(StoreId, subscription.Id, paymentId, 500.00m, DateTime.UtcNow);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        return hook.Id;
    }

    /// <summary>Seeds a minimal invoice row for a hook (fiscal evidence) so resolutions must refuse.</summary>
    private async Task SeedInvoiceForHookAsync(Guid hookId, string paymentId)
    {
        await using var db = _fixture.CreateContext();
        if (!await db.PlatformFiscalIssuers.AnyAsync(i => i.Id == IssuerId))
        {
            db.PlatformFiscalIssuers.Add(PlatformFiscalIssuer.Create(
                code: "ops-issuer",
                cuit: "20111111112",
                legalName: "Ops Issuer",
                ivaCondition: "Monotributo",
                defaultInvoiceLetter: "C",
                defaultCbteTipo: PlatformFacturaCMoney.FacturaCCbteTipo,
                defaultCreditNoteCbteTipo: PlatformFacturaCMoney.NotaCreditoCCbteTipo,
                manualPointOfSale: 1,
                automatedRecePointOfSale: 2,
                environment: "Homologacion",
                issuingMode: "ManualComprobantesEnLinea",
                utcNow: DateTime.UtcNow,
                isActive: true,
                id: IssuerId));
            await db.SaveChangesAsync();
        }

        var subscription = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        var charge = SubscriptionCharge.CreateApproved(
            StoreId, subscription.Id, SubscriptionPlan.SeedIds.B0, 500.00m, paymentId, DateTime.UtcNow);
        db.SubscriptionCharges.Add(charge);
        await db.SaveChangesAsync();

        var fiscalYearEnd = new DateOnly(DateTime.UtcNow.Year, 12, 31);
        var invoice = PlatformSubscriptionInvoice.CreatePending(
            StoreId,
            subscription.Id,
            charge.Id,
            hookId,
            paymentId,
            IssuerId,
            "Homologacion",
            "80",
            "20111111112",
            "Ops Store SA",
            "Monotributo",
            500.00m,
            "ManualComprobantesEnLinea",
            fiscalYearEnd,
            FiscalArchiveGuards.ComputeRetainUntil(fiscalYearEnd, 10),
            DateTime.UtcNow);
        db.PlatformSubscriptionInvoices.Add(invoice);
        await db.SaveChangesAsync();
    }

    private static string CreateAdminToken(
        string? oid = null,
        Guid? storeId = null,
        bool includeGroup = true,
        DateTime? authTime = null)
    {
        var now = DateTime.UtcNow;
        var nbf = now.AddMinutes(-1);
        var claims = new List<Claim>
        {
            new(PlatformAdminAuthDefaults.TenantIdClaimType, TenantId),
            new(JwtRegisteredClaimNames.Sub, "platform-admin-ops-user"),
            new("oid", oid ?? ActorOid),
            new(JwtRegisteredClaimNames.Iat, Epoch(nbf), ClaimValueTypes.Integer64),
            new(PlatformAdminAuthDefaults.AuthTimeClaimType, Epoch(authTime ?? nbf), ClaimValueTypes.Integer64),
            new(PlatformAdminAuthDefaults.AmrClaimType, "mfa"),
            new(PlatformAdminAuthDefaults.AcrsClaimType, PlatformAdminAuthDefaults.PlaceholderAuthenticationContext),
        };
        if (includeGroup)
            claims.Add(new Claim(PlatformAdminAuthDefaults.GroupsClaimType, GroupId));
        if (storeId is { } sid)
            claims.Add(new Claim("StoreId", sid.ToString("D")));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(PlatformAdminAuthDefaults.TestingHmacKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            notBefore: nbf,
            expires: now.AddMinutes(10),
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static HttpClient AdminClient(IntegrationTestFactory factory, string? token = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token ?? CreateAdminToken());
        return client;
    }

    private static string TodayArtDate() =>
        PlatformCbteFchWindow.ToIssueDate(DateTime.UtcNow).ToString("yyyy-MM-dd");

    private static string PastArtDate(int daysAgo) =>
        PlatformCbteFchWindow.ToIssueDate(DateTime.UtcNow).AddDays(-daysAgo).ToString("yyyy-MM-dd");

    private static string FutureArtDate(int daysAhead) =>
        PlatformCbteFchWindow.ToIssueDate(DateTime.UtcNow).AddDays(daysAhead).ToString("yyyy-MM-dd");

    private static StringContent Json(object body) =>
        new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    private async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    // ── Visibility ────────────────────────────────────────────────────────────

    [Fact]
    public async Task List_WithoutAuthorization_IsRejected()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/platform-admin/billing/invoice-hooks/needs-receptor");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task List_AdminTokenWithoutGroup_IsForbidden()
    {
        using var client = AdminClient(_factory, CreateAdminToken(includeGroup: false));
        var response = await client.GetAsync("/api/platform-admin/billing/invoice-hooks/needs-receptor");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_AdminTokenWithStoreIdClaim_IsRejected()
    {
        using var client = AdminClient(_factory, CreateAdminToken(storeId: StoreId));
        var response = await client.GetAsync("/api/platform-admin/billing/invoice-hooks/needs-receptor");
        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task List_StaleStepUp_IsForbidden()
    {
        using var client = AdminClient(_factory, CreateAdminToken(authTime: DateTime.UtcNow.AddHours(-2)));
        var response = await client.GetAsync("/api/platform-admin/billing/invoice-hooks/needs-receptor");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_FlagOff_Is404()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["Billing:PlatformInvoiceOpsEnabled"] = "false",
        });
        using var client = AdminClient(factory);
        var response = await client.GetAsync("/api/platform-admin/billing/invoice-hooks/needs-receptor");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task List_IsBounded_AndSeparatesDataFromOpsParks()
    {
        var now = DateTime.UtcNow;
        var oldest = await SeedParkedHookAsync(
            "pay-ops-list-1", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, now.AddDays(-20));
        await SeedParkedHookAsync(
            "pay-ops-list-2", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, now.AddDays(-15));
        await SeedParkedHookAsync(
            "pay-ops-list-3", PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, now.AddDays(-10));

        using var client = AdminClient(_factory);
        var response = await client.GetAsync(
            "/api/platform-admin/billing/invoice-hooks/needs-receptor?take=2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await ReadJsonAsync(response);
        Assert.Equal(3, body.GetProperty("totalParked").GetInt32());
        Assert.Equal(1, body.GetProperty("dataParkCount").GetInt32());
        Assert.Equal(2, body.GetProperty("nonDataParkCount").GetInt32());
        Assert.Equal(2, body.GetProperty("limit").GetInt32());
        Assert.True(body.GetProperty("truncated").GetBoolean());
        Assert.True(body.TryGetProperty("oldestCreatedAtUtc", out _));

        var hooks = body.GetProperty("hooks");
        Assert.Equal(2, hooks.GetArrayLength()); // bounded payload
        Assert.Equal(oldest, hooks[0].GetProperty("hookId").GetGuid()); // oldest first
        Assert.Equal("ops", hooks[0].GetProperty("kind").GetString());
        Assert.Equal(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, hooks[0].GetProperty("errorCode").GetString());
        Assert.False(hooks[0].GetProperty("hasInvoiceRow").GetBoolean());
        Assert.True(hooks[0].GetProperty("outsideWindowNow").GetBoolean());
        Assert.True(hooks[0].GetProperty("canRequeueWithDate").GetBoolean());
        Assert.True(hooks[0].GetProperty("canClose").GetBoolean());
        // Bounded contract: no receptor PII fields leak into the ops list.
        foreach (var forbidden in new[] { "receptorDocNro", "receptorName", "docNro", "cuit" })
            Assert.False(hooks[0].TryGetProperty(forbidden, out _), forbidden);
    }

    [Fact]
    public async Task List_TakeAboveCap_IsClampedTo200()
    {
        await SeedParkedHookAsync("pay-ops-clamp-1", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow);
        using var client = AdminClient(_factory);
        var response = await client.GetAsync(
            "/api/platform-admin/billing/invoice-hooks/needs-receptor?take=100000");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PlatformInvoiceOpsService.MaxLimit,
            (await ReadJsonAsync(response)).GetProperty("limit").GetInt32());
    }

    // ── Audited re-date ──────────────────────────────────────────────────────

    [Fact]
    public async Task RequeueWithDate_HappyPath_SetsOverrideWritesAudit_AndFeedsTheWorkerClaim()
    {
        var hookId = await SeedParkedHookAsync(
            "pay-ops-redate-1", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-20));

        using var client = AdminClient(_factory);
        var response = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = TodayArtDate(), reason = "contador item 16: invoice still owed" }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await ReadJsonAsync(response);
        Assert.Equal("Pending", body.GetProperty("status").GetString());
        Assert.Equal(TodayArtDate(), body.GetProperty("invoiceDateOverride").GetString());
        var auditId = body.GetProperty("auditId").GetGuid();
        Assert.NotEqual(Guid.Empty, auditId);

        await using (var db = _fixture.CreateContext())
        {
            var hook = await db.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
            Assert.Equal(SubscriptionInvoiceHookStatus.Pending, hook.Status);
            Assert.Equal(DateOnly.Parse(TodayArtDate()), hook.InvoiceDateOverride);
            Assert.Null(hook.LastErrorCode);
            Assert.NotNull(hook.ReceptorRequeuedAt);
            Assert.Null(hook.FiscalDocumentId);
            // No invoice row is created by the resolution (issuance stays behind the worker flag).
            Assert.False(await db.PlatformSubscriptionInvoices.AnyAsync(i => i.SubscriptionInvoiceHookId == hookId));
            // No fiscal snapshot is written/NULLed: require that no invoice row exists at all.
        }

        await using (var conn = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                SELECT "ActorOid", "ActorTid", "Action", "ResourceType", "ResourceId", "Reason",
                       "BeforeJson"::text, "AfterJson"::text
                FROM "PlatformAudits" WHERE "Id" = @id
                """, conn);
            cmd.Parameters.AddWithValue("id", auditId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(ActorOid, reader.GetString(0));
            Assert.Equal(TenantId, reader.GetString(1));
            Assert.Equal(PlatformAudit.Actions.InvoiceHookRequeueWithDate, reader.GetString(2));
            Assert.Equal(PlatformAudit.ResourceTypes.SubscriptionInvoiceHook, reader.GetString(3));
            Assert.Equal(hookId.ToString("D"), reader.GetString(4));
            Assert.Equal("contador item 16: invoice still owed", reader.GetString(5));
            Assert.Contains("NeedsReceptor", reader.GetString(6));
            Assert.Contains("Pending", reader.GetString(7));
            Assert.Contains(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, reader.GetString(6));
        }

        // The product path out of Status 3 is real: the flag-gated worker claim carries the override.
        using var scope = _factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<IPlatformSubscriptionInvoiceOutbox>();
        IReadOnlyList<PlatformSubscriptionInvoiceHookClaim> claims;
        using (tenant.RunAsPlatform("test-ops-claim"))
            claims = await outbox.ClaimPendingAsync(10);
        var claim = Assert.Single(claims, c => c.HookId == hookId);
        Assert.Equal(DateOnly.Parse(TodayArtDate()), claim.InvoiceDateOverride);
    }

    [Fact]
    public async Task RequeueWithDate_DataPark_IsRefused()
    {
        var hookId = await SeedParkedHookAsync(
            "pay-ops-redate-data", PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing,
            DateTime.UtcNow.AddDays(-20));

        using var client = AdminClient(_factory);
        var response = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = TodayArtDate(), reason = "ops must not fix data parks" }));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("DATA_PARK_STORE_OWNED", await response.Content.ReadAsStringAsync());

        await using var db = _fixture.CreateContext();
        var hook = await db.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
        Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
    }

    [Fact]
    public async Task RequeueWithDate_DateBeforeCharge_IsRefusedByNoBackdateGuard_AndValidDateStillSucceeds()
    {
        // Discriminating case: the hook ART date is today-5 and the requested date is today-8.
        // Both are INSIDE the official ±10-day window, so only the never-backdate guard can
        // reject the request (a 20-day-old hook + -20 days would be rejected by the window check
        // instead and would not exercise the guard).
        var hookId = await SeedParkedHookAsync(
            "pay-ops-redate-backdate", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-5));

        using var client = AdminClient(_factory);
        var response = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = PastArtDate(8), reason = "backdating attempt" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("backdate", body); // the no-backdate message, not the window message
        Assert.DoesNotContain("official", body);

        // Sanity: the same hook accepts a valid inside-window date, proving the rejection above
        // was the backdate guard and the hook is resolvable.
        var valid = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = TodayArtDate(), reason = "valid inside-window re-date" }));
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Equal("Pending", (await ReadJsonAsync(valid)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task RequeueWithDate_DateOutsideWindow_IsRejected()
    {
        var hookId = await SeedParkedHookAsync(
            "pay-ops-redate-window", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-20));

        using var client = AdminClient(_factory);
        var response = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = PastArtDate(11), reason = "outside the window" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RequeueWithDate_FutureDate_IsRejected()
    {
        var hookId = await SeedParkedHookAsync(
            "pay-ops-redate-future", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-20));

        using var client = AdminClient(_factory);
        var response = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = FutureArtDate(1), reason = "future dated" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RequeueWithDate_MissingDateOrReason_Is400()
    {
        var hookId = await SeedParkedHookAsync(
            "pay-ops-redate-required", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-20));

        using var client = AdminClient(_factory);
        var missingDate = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { reason = "no date" }));
        Assert.Equal(HttpStatusCode.BadRequest, missingDate.StatusCode);

        var missingReason = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = TodayArtDate(), reason = " " }));
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
    }

    [Fact]
    public async Task Resolutions_RefuseHooksWithInvoiceEvidence()
    {
        var hookId = await SeedParkedHookAsync(
            "pay-ops-evidence", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-20));
        await SeedInvoiceForHookAsync(hookId, "pay-ops-evidence");

        using var client = AdminClient(_factory);
        var requeue = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = TodayArtDate(), reason = "must refuse" }));
        Assert.Equal(HttpStatusCode.Conflict, requeue.StatusCode);
        Assert.Contains("INVOICE_EVIDENCE_PRESENT", await requeue.Content.ReadAsStringAsync());

        var close = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/close-not-invoiceable",
            Json(new { reason = "must refuse" }));
        Assert.Equal(HttpStatusCode.Conflict, close.StatusCode);

        await using var db = _fixture.CreateContext();
        var hook = await db.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
        Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
    }

    [Fact]
    public async Task Resolutions_UnknownHook_Is404()
    {
        using var client = AdminClient(_factory);
        var requeue = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{Guid.NewGuid()}/requeue-with-date",
            Json(new { invoiceDate = TodayArtDate(), reason = "unknown" }));
        Assert.Equal(HttpStatusCode.NotFound, requeue.StatusCode);

        var close = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{Guid.NewGuid()}/close-not-invoiceable",
            Json(new { reason = "unknown" }));
        Assert.Equal(HttpStatusCode.NotFound, close.StatusCode);
    }

    [Fact]
    public async Task RequeueWithDate_NonParkedHook_IsRefused()
    {
        var hookId = await SeedPendingHookAsync("pay-ops-pending");

        using var client = AdminClient(_factory);
        var response = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = TodayArtDate(), reason = "not parked" }));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("HOOK_NOT_PARKED", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RequeueWithDate_FlagOff_Is404()
    {
        var hookId = await SeedParkedHookAsync(
            "pay-ops-redate-flagoff", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-20));

        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["Billing:PlatformInvoiceOpsEnabled"] = "false",
        });
        using var client = AdminClient(factory);
        var response = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/requeue-with-date",
            Json(new { invoiceDate = TodayArtDate(), reason = "flag off" }));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ── Audited close ────────────────────────────────────────────────────────

    [Fact]
    public async Task CloseNotInvoiceable_HappyPath_IsTerminalWithAuditReason()
    {
        var hookId = await SeedParkedHookAsync(
            "pay-ops-close-1", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-30));

        using var client = AdminClient(_factory);
        var response = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/close-not-invoiceable",
            Json(new { reason = "refund issued before any Factura C for this charge; ticket #1328; two-person approval recorded" }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await ReadJsonAsync(response);
        Assert.Equal("NotInvoiceable", body.GetProperty("status").GetString());
        var auditId = body.GetProperty("auditId").GetGuid();

        await using (var db = _fixture.CreateContext())
        {
            var hook = await db.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
            Assert.Equal(SubscriptionInvoiceHookStatus.NotInvoiceable, hook.Status);
            // The original park code is kept for traceability; the reason is in the audit row.
            Assert.Equal(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, hook.LastErrorCode);
            Assert.Null(hook.FiscalDocumentId);
            Assert.False(await db.PlatformSubscriptionInvoices.AnyAsync(i => i.SubscriptionInvoiceHookId == hookId));
        }

        await using (var conn = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                SELECT "Action", "ResourceType", "Reason", "AfterJson"::text
                FROM "PlatformAudits" WHERE "Id" = @id
                """, conn);
            cmd.Parameters.AddWithValue("id", auditId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(PlatformAudit.Actions.InvoiceHookCloseNotInvoiceable, reader.GetString(0));
            Assert.Equal(PlatformAudit.ResourceTypes.SubscriptionInvoiceHook, reader.GetString(1));
            Assert.Equal("refund issued before any Factura C for this charge; ticket #1328; two-person approval recorded", reader.GetString(2));
            Assert.Contains("NotInvoiceable", reader.GetString(3));
        }

        // Repeat is refused (terminal): clear result, no second audit row.
        var repeat = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/close-not-invoiceable",
            Json(new { reason = "again" }));
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
        Assert.Contains("HOOK_NOT_PARKED", await repeat.Content.ReadAsStringAsync());

        await using (var check = _fixture.CreateContext())
        {
            Assert.Equal(
                1,
                await check.PlatformAudits.CountAsync(a => a.ResourceId == hookId.ToString("D")));
        }
    }

    [Fact]
    public async Task CloseNotInvoiceable_RequiresReason_AndRefusesDataParks()
    {
        var opsHook = await SeedParkedHookAsync(
            "pay-ops-close-noreason", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-30));
        var dataHook = await SeedParkedHookAsync(
            "pay-ops-close-data", PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing,
            DateTime.UtcNow.AddDays(-30));

        using var client = AdminClient(_factory);
        var noReason = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{opsHook}/close-not-invoiceable",
            Json(new { reason = "   " }));
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

        var dataPark = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{dataHook}/close-not-invoiceable",
            Json(new { reason = "ops must not close the store's data park" }));
        Assert.Equal(HttpStatusCode.Conflict, dataPark.StatusCode);
        Assert.Contains("DATA_PARK_STORE_OWNED", await dataPark.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Resolution_ReasonIsControlCharStrippedAndBounded()
    {
        var closeHook = await SeedParkedHookAsync(
            "pay-ops-reason-sanitize", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-30));
        var rejectHook = await SeedParkedHookAsync(
            "pay-ops-reason-too-long", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-30));

        using var client = AdminClient(_factory);
        var sanitized = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{closeHook}/close-not-invoiceable",
            Json(new
            {
                reason = "refund issued before any Factura C\n\tfor this charge; ticket #1328; two-person approval",
            }));
        Assert.Equal(HttpStatusCode.OK, sanitized.StatusCode);

        await using (var conn = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """SELECT "Reason" FROM "PlatformAudits" WHERE "ResourceId" = @id""", conn);
            cmd.Parameters.AddWithValue("id", closeHook.ToString("D"));
            var stored = Assert.IsType<string>(await cmd.ExecuteScalarAsync());
            Assert.DoesNotContain('\n', stored);
            Assert.DoesNotContain('\t', stored);
            Assert.Equal(
                "refund issued before any Factura Cfor this charge; ticket #1328; two-person approval",
                stored);
        }

        var tooLong = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{rejectHook}/close-not-invoiceable",
            Json(new { reason = new string('a', 513) }));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);

        await using var db = _fixture.CreateContext();
        var rejected = await db.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == rejectHook);
        Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, rejected.Status);
    }

    [Fact]
    public async Task CloseNotInvoiceable_FlagOff_Is404()
    {
        var hookId = await SeedParkedHookAsync(
            "pay-ops-close-flagoff", PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, DateTime.UtcNow.AddDays(-30));

        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["Billing:PlatformInvoiceOpsEnabled"] = "false",
        });
        using var client = AdminClient(factory);
        var response = await client.PostAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId}/close-not-invoiceable",
            Json(new { reason = "flag off" }));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static string Epoch(DateTime utc) =>
        ((long)(utc.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds).ToString();
}
