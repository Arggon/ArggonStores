using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Fiscal;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Billing.Receptor;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Billing.Sandbox;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>
/// #974 / 2b: outbox worker end-to-end on real PostgreSQL (fake ARCA adapter). Proves the
/// manual/automated split, Security P3 amount-from-claim, terminal hook transitions, the
/// DEFINER-authorized persistence and that a slow gateway never blocks charge-path inserts.
/// </summary>
public class PlatformSubscriptionInvoiceWorkerPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceWorkerPostgreSqlTests>>,
        IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("974d0001-0000-4000-8000-000000000001");
    private static readonly Guid IssuerId = Guid.Parse("974d0002-0000-4000-8000-000000000002");
    private static readonly Guid SubscriptionId = Guid.Parse("974d0004-0000-4000-8000-000000000004");
    private static readonly DateTime Now = new(2026, 11, 6, 12, 0, 0, DateTimeKind.Utc);
    private const string PaymentId = "pay-974d-1";
    private const decimal HookAmountArs = 1234.56m;
    /// <summary>Deliberately different from the hook amount: the claim row must win (P3).</summary>
    private const decimal StaleChargeAmountArs = 9999.99m;

    private readonly PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceWorkerPostgreSqlTests> _fixture;
    private readonly FakePlatformFiscalIssuerResolver _issuerResolver = new();
    private readonly PostgreSqlGateway _gateway = new();
    private WebApplicationFactory<Program> _factory = null!;

    public PlatformSubscriptionInvoiceWorkerPostgreSqlTests(
        PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceWorkerPostgreSqlTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await SeedB0PlanAsync();
        await SeedAsync();

        _factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["Billing:PlatformInvoicingEnabled"] = "true",
                ["Billing:PlatformInvoicingEnvironment"] = "Homologacion",
                ["Billing:PlatformInvoicingLeaseSeconds"] = "300",
                ["Billing:PlatformInvoicingGatewayTimeoutSeconds"] = "5",
                // #974 receptor: test-only seed with distinctive IDs (never real ARCA values).
                ["Billing:Receptor:ConditionSeed:0:Key"] = "Monotributo",
                ["Billing:Receptor:ConditionSeed:0:CondicionIvaReceptorId"] = "91",
                ["Billing:Receptor:ConditionSeed:1:Key"] = "ConsumidorFinal",
                ["Billing:Receptor:ConditionSeed:1:CondicionIvaReceptorId"] = "94",
            },
            configureTestServices: services =>
            {
                services.RemoveAll<IPlatformFiscalIssuerResolver>();
                services.AddSingleton<IPlatformFiscalIssuerResolver>(_issuerResolver);
                services.RemoveAll<IPlatformSubscriptionInvoicingGateway>();
                services.AddSingleton<IPlatformSubscriptionInvoicingGateway>(_gateway);
            });
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task AutomatedMode_Sweep_IssuesFacturaC_WithClaimedAmount_AndNeverDoubleIssues()
    {
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));

        await SweepAsync();
        await SweepAsync(); // second sweep must not issue a second comprobante

        Assert.Equal(1, _gateway.RequestCaeCalls);
        var request = Assert.Single(_gateway.Requests);
        // Security P3: amount comes from the claimed hook row (1234.56), not the stale charge (9999.99).
        Assert.Equal(HookAmountArs, request.ImpTotal);

        var (hook, invoice, attempts) = await LoadAsync();
        Assert.Equal(SubscriptionInvoiceHookStatus.Issued, hook.Status);
        Assert.Equal(invoice.Id, hook.FiscalDocumentId);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, invoice.Status);
        Assert.Equal(HookAmountArs, invoice.AmountArs);
        Assert.Equal(1L, invoice.CbteNro);
        Assert.Equal(PlatformFacturaCMoney.FacturaCCbteTipo, invoice.CbteTipo);
        Assert.Equal(2, invoice.PtoVta); // AutomatedRecePointOfSale
        Assert.False(string.IsNullOrWhiteSpace(invoice.Cae));
        Assert.False(string.IsNullOrWhiteSpace(invoice.QrJson));
        Assert.Empty(attempts);
        // Every CAE request carries CondicionIVAReceptorId (mandatory from 01/12/2026, error 10246).
        Assert.Equal(91, request.CondicionIvaReceptorId);
        Assert.Equal(80, request.ReceiverDocTipo);
    }

    [Fact]
    public async Task DniReceptorProfile_Sweep_IssuesWithDocTipo96_AndConditionId()
    {
        // AC-17: a Consumidor final + DNI profile issues; it does not fail closed.
        await SetReceptorProfileAsync("ConsumidorFinal", 94, 96, "12345678", "Ana Pérez");
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));

        await SweepAsync();

        var request = Assert.Single(_gateway.Requests);
        Assert.Equal(96, request.ReceiverDocTipo);
        Assert.Equal(12345678L, request.ReceiverDocNro);
        Assert.Equal(94, request.CondicionIvaReceptorId);
        var (hook, invoice, _) = await LoadAsync();
        Assert.Equal(SubscriptionInvoiceHookStatus.Issued, hook.Status);
        Assert.Equal("96", invoice.ReceiverDocTipo);
        Assert.Equal("ConsumidorFinal", invoice.ReceiverIvaCondition);
    }

    [Fact]
    public async Task SavedKeyNoLongerResolves_Sweep_FailsReceiverCuitMissing_WithoutGatewayCall()
    {
        // AC-22: Exento is not in the configured source → fail closed at issue time.
        await SetReceptorProfileAsync("Exento", 93, 80, "20111111112", "Exenta SA");
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));

        await SweepAsync();

        Assert.Equal(0, _gateway.RequestCaeCalls);
        Assert.Equal(0, _gateway.GetLastAuthorizedCalls);
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var db = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreId, "test-verify-receptor"))
        {
            var hook = await db.SubscriptionInvoiceHooks.AsNoTracking()
                .SingleAsync(h => h.StoreId == StoreId && h.AuthorizedPaymentId == PaymentId);
            Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
            Assert.Equal(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, hook.LastErrorCode);
            Assert.False(await db.PlatformSubscriptionInvoices.AnyAsync(i => i.SubscriptionInvoiceHookId == hook.Id));
        }
    }

    [Fact]
    public async Task TicketFiscalDataOnly_NoReceptorProfile_FailsClosed()
    {
        // The ticket Cuit/IvaCondition is not the receptor profile (Designer SPEC D4).
        await using (var db = _fixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                UPDATE "Stores"
                SET "ReceptorConditionKey" = NULL,
                    "ReceptorCondicionIvaId" = NULL,
                    "ReceptorDocTipo" = NULL,
                    "ReceptorDocNro" = NULL,
                    "ReceptorName" = NULL
                WHERE "Id" = {0}
                """,
                StoreId);
        }
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.ManualComprobantesEnLinea));

        await SweepAsync();

        Assert.Equal(0, _gateway.RequestCaeCalls);
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var verify = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreId, "test-verify-ticket-only"))
        {
            var hook = await verify.SubscriptionInvoiceHooks.AsNoTracking()
                .SingleAsync(h => h.StoreId == StoreId && h.AuthorizedPaymentId == PaymentId);
            Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
            Assert.Equal(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, hook.LastErrorCode);
        }
    }

    [Fact]
    public async Task NeedsReceptor_AfterPromote_SweepIssuesFacturaC()
    {
        await using (var db = _fixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                UPDATE "Stores"
                SET "ReceptorConditionKey" = NULL,
                    "ReceptorCondicionIvaId" = NULL,
                    "ReceptorDocTipo" = NULL,
                    "ReceptorDocNro" = NULL,
                    "ReceptorName" = NULL
                WHERE "Id" = {0}
                """,
                StoreId);
        }
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));

        await SweepAsync();

        Assert.Equal(0, _gateway.RequestCaeCalls);
        Guid hookId;
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using (var verify = _fixture.CreateContext(tenant))
        using (tenant.RunAs(StoreId, "test-verify-needs-receptor"))
        {
            var hook = await verify.SubscriptionInvoiceHooks.AsNoTracking()
                .SingleAsync(h => h.StoreId == StoreId && h.AuthorizedPaymentId == PaymentId);
            Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
            hookId = hook.Id;
            Assert.False(await verify.PlatformSubscriptionInvoices.AnyAsync(i => i.SubscriptionInvoiceHookId == hook.Id));
        }

        await SetReceptorProfileAsync("Monotributo", 91, 80, "20111111112", "974d Store SA");
        await using (var db = _fixture.CreateContext())
        {
            var repo = new ReceptorProfileRepository(db);
            Assert.True(await repo.TryPromoteAsync(StoreId, hookId, Now));
        }

        await SweepAsync();

        Assert.Equal(1, _gateway.RequestCaeCalls);
        var (issued, invoice, _) = await LoadAsync();
        Assert.Equal(SubscriptionInvoiceHookStatus.Issued, issued.Status);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, invoice.Status);
    }

    private async Task SetReceptorProfileAsync(string key, int id, int docTipo, string docNro, string name)
    {
        await using var db = _fixture.CreateContext();
        var store = await db.Stores.SingleAsync(s => s.Id == StoreId);
        store.SetReceptorProfile(key, id, docTipo, docNro, name, Now);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task ManualMode_Sweep_ParksPendingManual_WithoutGatewayCall()
    {
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.ManualComprobantesEnLinea));

        await SweepAsync();

        Assert.Equal(0, _gateway.RequestCaeCalls);
        Assert.Equal(0, _gateway.GetLastAuthorizedCalls);

        var (hook, invoice, _) = await LoadAsync();
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, hook.Status);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.PendingManual, invoice.Status);
        Assert.Null(invoice.CbteNro);
        Assert.Equal(HookAmountArs, invoice.AmountArs);
    }

    [Fact]
    public async Task GatewayFailure_Sweep_MarksHookFailed_AndKeepsReservedNumberForReconcile()
    {
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));
        _gateway.FailRequests = true;

        await SweepAsync();

        var (hook, invoice, attempts) = await LoadAsync();
        Assert.Equal(SubscriptionInvoiceHookStatus.Failed, hook.Status);
        Assert.Equal(PlatformSubscriptionInvoiceProcessor.ErrorArcaUnknown, hook.LastErrorCode);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Unknown, invoice.Status);
        Assert.Equal(1L, invoice.CbteNro); // never released on ambiguous/timeout
        var attempt = Assert.Single(attempts);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptOutcome.EnteredUnknown, attempt.Outcome);
    }

    [Fact]
    public async Task SlowGateway_DoesNotBlock_ChargePathInsert()
    {
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));
        _gateway.BlockRequests = true;

        var scopeFactory = _factory.Services.GetRequiredService<IServiceScopeFactory>();
        var service = new ArggonStores.Api.Services.PlatformSubscriptionInvoiceService(
            scopeFactory,
            _factory.Services.GetRequiredService<ILogger<ArggonStores.Api.Services.PlatformSubscriptionInvoiceService>>());
        var sweep = Task.Run(() => service.SweepAsync(CancellationToken.None));
        await _gateway.WaitUntilRequestStartedAsync(TimeSpan.FromSeconds(10));

        // While the worker is parked in ARCA, the charge/access path still appends a charge+hook.
        var insert = Task.Run(async () =>
        {
            using var scope = scopeFactory.CreateScope();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            using (tenant.RunAs(StoreId, "test-charge-insert"))
            {
                var ledger = scope.ServiceProvider.GetRequiredService<ISubscriptionBillingLedger>();
                var now = DateTime.UtcNow;
                await ledger.AddChargeAsync(SubscriptionCharge.CreateApproved(
                    StoreId, SubscriptionId, SubscriptionPlan.SeedIds.B0, 100.00m, "pay-974d-slow-2", now));
                await ledger.AddHookAsync(SubscriptionInvoiceHook.CreatePending(
                    StoreId, SubscriptionId, "pay-974d-slow-2", 100.00m, now));
                await ledger.SaveAsync();
            }
        });

        var completed = await Task.WhenAny(insert, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(insert, completed);
        await insert;

        _gateway.ReleaseBlockedRequests();
        await sweep;

        var (hook, invoice, _) = await LoadAsync();
        Assert.Equal(SubscriptionInvoiceHookStatus.Issued, hook.Status);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, invoice.Status);
    }

    [Fact]
    public async Task OutsideCbteFchWindow_Sweep_ParksNeedsReceptor_WithoutGatewayCall()
    {
        // Hook created far outside the ±10 ART day window → auto-issue blocked, never backdated.
        // CreatedAt comes from CreatePending(utcNow) — no private-setter reflection.
        await ReplaceHookAsync(createdAtUtc: DateTime.UtcNow.AddDays(-40));

        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));
        await SweepAsync();

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var scoped = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreId, "test-verify-window"))
        {
            var hook = await scoped.SubscriptionInvoiceHooks.AsNoTracking()
                .SingleAsync(h => h.StoreId == StoreId && h.AuthorizedPaymentId == PaymentId);
            Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
            Assert.Equal(
                PlatformCbteFchWindow.ErrorOutsideCbteFchWindow,
                hook.LastErrorCode);
            Assert.False(await scoped.PlatformSubscriptionInvoices.AnyAsync(
                i => i.SubscriptionInvoiceHookId == hook.Id));
        }
        Assert.Equal(0, _gateway.RequestCaeCalls);
    }

    [Fact]
    public async Task AuthorizedInvoice_ReclaimedAfterWindow_ConvergesIssued_KeepsCae()
    {
        // Crash between Authorized and MarkIssued: hook still Pending, invoice has CAE,
        // CreatedAt is outside the window. Gate must NOT MarkFailed — ProcessAsync converges.
        var ancient = DateTime.UtcNow.AddDays(-40);
        var hookId = await ReplaceHookAsync(createdAtUtc: ancient);
        await SeedAuthorizedInvoiceAsync(hookId, PaymentId, HookAmountArs);

        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));
        await SweepAsync();

        var (hook, invoice, _) = await LoadAsync();
        Assert.Equal(SubscriptionInvoiceHookStatus.Issued, hook.Status);
        Assert.Equal(invoice.Id, hook.FiscalDocumentId);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, invoice.Status);
        Assert.Equal("12345678901234", invoice.Cae);
        Assert.Null(hook.LastErrorCode);
        Assert.Equal(0, _gateway.RequestCaeCalls);
    }

    [Fact]
    public async Task SlaBreach_HeldLeasePastSla_LogsWarning()
    {
        // Stuck Pending with held lease older than SLA — not claimable, must still alert.
        await using (var db = _fixture.CreateContext())
        {
            var old = await db.SubscriptionInvoiceHooks.SingleAsync(
                h => h.StoreId == StoreId && h.AuthorizedPaymentId == PaymentId);
            db.SubscriptionInvoiceHooks.Remove(old);
            var created = DateTime.UtcNow.AddHours(-48);
            var hook = SubscriptionInvoiceHook.CreatePending(
                StoreId, SubscriptionId, PaymentId, HookAmountArs, created);
            hook.MarkClaimed(DateTime.UtcNow, TimeSpan.FromHours(2)); // held lease
            db.SubscriptionInvoiceHooks.Add(hook);
            await db.SaveChangesAsync();
        }

        await using var factory = NewFactory(slaHours: 24);
        var logger = new CapturingLogger<ArggonStores.Api.Services.PlatformSubscriptionInvoiceService>();
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));
        await SweepAsync(factory, logger);

        Assert.Contains(
            logger.Entries,
            e => e.Level == LogLevel.Warning && e.Message.Contains("PlatformInvoiceSlaBreach", StringComparison.Ordinal));
        Assert.Equal(0, _gateway.RequestCaeCalls); // held lease → not claimed / not issued
    }

    [Fact]
    public async Task SlaBreach_RequestingInvoicePastSla_LogsWarning()
    {
        var created = DateTime.UtcNow.AddHours(-48);
        var hookId = await ReplaceHookAsync(createdAtUtc: created);
        await SeedRequestingInvoiceAsync(hookId, PaymentId, HookAmountArs);

        await using var factory = NewFactory(slaHours: 24);
        var logger = new CapturingLogger<ArggonStores.Api.Services.PlatformSubscriptionInvoiceService>();
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));
        await SweepAsync(factory, logger);

        Assert.Contains(
            logger.Entries,
            e => e.Level == LogLevel.Warning && e.Message.Contains("PlatformInvoiceSlaBreach", StringComparison.Ordinal));
        Assert.Equal(0, _gateway.RequestCaeCalls);
    }

    [Fact]
    public async Task SlaNonBreach_HeldLeaseWithinSla_DoesNotLog()
    {
        await using (var db = _fixture.CreateContext())
        {
            var old = await db.SubscriptionInvoiceHooks.SingleAsync(
                h => h.StoreId == StoreId && h.AuthorizedPaymentId == PaymentId);
            db.SubscriptionInvoiceHooks.Remove(old);
            var created = DateTime.UtcNow.AddMinutes(-30); // within 24h SLA
            var hook = SubscriptionInvoiceHook.CreatePending(
                StoreId, SubscriptionId, PaymentId, HookAmountArs, created);
            hook.MarkClaimed(DateTime.UtcNow, TimeSpan.FromHours(2));
            db.SubscriptionInvoiceHooks.Add(hook);
            await db.SaveChangesAsync();
        }

        await using var factory = NewFactory(slaHours: 24);
        var logger = new CapturingLogger<ArggonStores.Api.Services.PlatformSubscriptionInvoiceService>();
        _issuerResolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));
        await SweepAsync(factory, logger);

        Assert.DoesNotContain(
            logger.Entries,
            e => e.Message.Contains("PlatformInvoiceSlaBreach", StringComparison.Ordinal));
    }

    private WebApplicationFactory<Program> NewFactory(int slaHours = 720) =>
        new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["Billing:PlatformInvoicingEnabled"] = "true",
                ["Billing:PlatformInvoicingEnvironment"] = "Homologacion",
                ["Billing:PlatformInvoicingLeaseSeconds"] = "300",
                ["Billing:PlatformInvoicingGatewayTimeoutSeconds"] = "5",
                ["Billing:PlatformInvoicingIssueSlaHours"] = slaHours.ToString(),
            },
            configureTestServices: services =>
            {
                services.RemoveAll<IPlatformFiscalIssuerResolver>();
                services.AddSingleton<IPlatformFiscalIssuerResolver>(_issuerResolver);
                services.RemoveAll<IPlatformSubscriptionInvoicingGateway>();
                services.AddSingleton<IPlatformSubscriptionInvoicingGateway>(_gateway);
            });

    private async Task SweepAsync(
        WebApplicationFactory<Program>? factory = null,
        ILogger<ArggonStores.Api.Services.PlatformSubscriptionInvoiceService>? logger = null)
    {
        var f = factory ?? _factory;
        var scopeFactory = f.Services.GetRequiredService<IServiceScopeFactory>();
        var service = new ArggonStores.Api.Services.PlatformSubscriptionInvoiceService(
            scopeFactory,
            logger ?? f.Services.GetRequiredService<ILogger<ArggonStores.Api.Services.PlatformSubscriptionInvoiceService>>(),
            period: TimeSpan.FromHours(1),
            timeProvider: f.Services.GetRequiredService<TimeProvider>());
        await service.SweepAsync(CancellationToken.None);
    }

    private async Task<Guid> ReplaceHookAsync(DateTime createdAtUtc)
    {
        await using var db = _fixture.CreateContext();
        var old = await db.SubscriptionInvoiceHooks.SingleAsync(
            h => h.StoreId == StoreId && h.AuthorizedPaymentId == PaymentId);
        db.SubscriptionInvoiceHooks.Remove(old);
        var hook = SubscriptionInvoiceHook.CreatePending(
            StoreId, SubscriptionId, PaymentId, HookAmountArs, createdAtUtc);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        return hook.Id;
    }

    private async Task SeedAuthorizedInvoiceAsync(Guid hookId, string authorizedPaymentId, decimal amountArs)
    {
        await using var db = _fixture.CreateContext();
        var charge = await db.SubscriptionCharges.SingleAsync(
            c => c.StoreId == StoreId && c.ProviderPaymentId == authorizedPaymentId);
        var fiscalYearEnd = new DateOnly(Now.Year, 12, 31);
        var invoice = PlatformSubscriptionInvoice.CreatePending(
            StoreId,
            SubscriptionId,
            charge.Id,
            hookId,
            authorizedPaymentId,
            IssuerId,
            "Homologacion",
            "80",
            "20111111112",
            "974d Store SA",
            "Monotributo",
            amountArs,
            "AutomatedRece",
            fiscalYearEnd,
            FiscalArchiveGuards.ComputeRetainUntil(fiscalYearEnd, 10),
            Now);
        db.PlatformSubscriptionInvoices.Add(invoice);
        await db.SaveChangesAsync();
        invoice.AssignNumber(PlatformFacturaCMoney.FacturaCCbteTipo, 2, 1000, Now);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            SELECT public.platform_subscription_invoice_mark_authorized(
                {invoice.Id}, {"12345678901234"}, {new DateOnly(2026, 11, 16)}, {new DateOnly(2026, 10, 1)},
                {(string?)null}, {(string?)null}, {(string?)null}, {(string?)null}, {(string?)null},
                {"A"}, {(string?)null})
            """);
    }

    private async Task SeedRequestingInvoiceAsync(Guid hookId, string authorizedPaymentId, decimal amountArs)
    {
        await using var db = _fixture.CreateContext();
        var charge = await db.SubscriptionCharges.SingleAsync(
            c => c.StoreId == StoreId && c.ProviderPaymentId == authorizedPaymentId);
        var fiscalYearEnd = new DateOnly(Now.Year, 12, 31);
        var invoice = PlatformSubscriptionInvoice.CreatePending(
            StoreId,
            SubscriptionId,
            charge.Id,
            hookId,
            authorizedPaymentId,
            IssuerId,
            "Homologacion",
            "80",
            "20111111112",
            "974d Store SA",
            "Monotributo",
            amountArs,
            "AutomatedRece",
            fiscalYearEnd,
            FiscalArchiveGuards.ComputeRetainUntil(fiscalYearEnd, 10),
            Now);
        db.PlatformSubscriptionInvoices.Add(invoice);
        await db.SaveChangesAsync();
        invoice.AssignNumber(PlatformFacturaCMoney.FacturaCCbteTipo, 2, 1001, Now);
        await db.SaveChangesAsync();
    }

    private async Task SeedB0PlanAsync()
    {
        await using var db = _fixture.CreateContext();
        if (await db.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        db.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Emprendedor",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            DateTime.UtcNow));
        await db.SaveChangesAsync();
    }

    private async Task SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        var store = new Store(StoreId, "974d Store", "1 Invoice St", null, null, null, null, null, null, "invoice-974d", Now);
        store.UpdateFiscalData("20111111112", "974d Store SA", IvaCondition.Monotributo, null, null);
        // task-974-receptor-doc-required: the receiver comes from the receptor profile only.
        store.SetReceptorProfile("Monotributo", 91, 80, "20111111112", "974d Store SA", Now);
        db.Stores.Add(store);

        var subscription = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.Id))!.SetValue(subscription, SubscriptionId);
        db.StoreSubscriptions.Add(subscription);

        db.SubscriptionCharges.Add(SubscriptionCharge.CreateApproved(
            StoreId, SubscriptionId, SubscriptionPlan.SeedIds.B0, StaleChargeAmountArs, PaymentId, Now));

        db.SubscriptionInvoiceHooks.Add(SubscriptionInvoiceHook.CreatePending(
            StoreId, SubscriptionId, PaymentId, HookAmountArs, Now));

        db.PlatformFiscalIssuers.Add(PlatformFiscalIssuer.Create(
            code: "invoice-worker-issuer",
            cuit: "20111111112",
            legalName: "Invoice Worker Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: PlatformFacturaCMoney.FacturaCCbteTipo,
            defaultCreditNoteCbteTipo: PlatformFacturaCMoney.NotaCreditoCCbteTipo,
            manualPointOfSale: 1,
            automatedRecePointOfSale: 2,
            environment: "Homologacion",
            issuingMode: "AutomatedRece",
            utcNow: Now,
            keyVaultCertName: "platform-arca-issuer",
            keyVaultCertVersion: "v1",
            isActive: true,
            id: IssuerId));

        await db.SaveChangesAsync();
    }

    private async Task<(
        SubscriptionInvoiceHook Hook,
        PlatformSubscriptionInvoice Invoice,
        List<PlatformSubscriptionInvoiceAttempt> Attempts)> LoadAsync()
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var db = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreId, "test-verify-invoice"))
        {
            var hook = await db.SubscriptionInvoiceHooks.AsNoTracking()
                .SingleAsync(h => h.StoreId == StoreId && h.AuthorizedPaymentId == PaymentId);
            var invoice = await db.PlatformSubscriptionInvoices.AsNoTracking()
                .SingleAsync(i => i.StoreId == StoreId && i.AuthorizedPaymentId == PaymentId);
            var attempts = await db.PlatformSubscriptionInvoiceAttempts.AsNoTracking()
                .Where(a => a.InvoiceId == invoice.Id)
                .ToListAsync();
            return (hook, invoice, attempts);
        }
    }

    private static PlatformFiscalIssuerSnapshot NewIssuer(PlatformIssuingMode mode) =>
        PlatformFiscalIssuerSnapshot.Create(
            id: IssuerId,
            code: "invoice-worker-issuer",
            cuit: "20111111112",
            legalName: "Invoice Worker Issuer",
            ivaCondition: PlatformIssuerIvaCondition.Monotributo,
            defaultInvoiceLetter: "C",
            defaultCbteTipo: PlatformFacturaCMoney.FacturaCCbteTipo,
            defaultCreditNoteCbteTipo: PlatformFacturaCMoney.NotaCreditoCCbteTipo,
            manualPointOfSale: 1,
            automatedRecePointOfSale: 2,
            environment: PlatformFiscalEnvironment.Homologacion,
            issuingMode: mode,
            keyVaultCertName: mode == PlatformIssuingMode.AutomatedRece ? "platform-arca-issuer" : null,
            keyVaultCertVersion: mode == PlatformIssuingMode.AutomatedRece ? "v1" : null,
            isActive: true);

    /// <summary>ARCA adapter double: scriptable authorize/reject/throw/block, never network.</summary>
    private sealed class PostgreSqlGateway : IPlatformSubscriptionInvoicingGateway
    {
        private readonly TaskCompletionSource _requestStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool FailRequests { get; set; }
        public bool BlockRequests { get; set; }
        public int GetLastAuthorizedCalls { get; private set; }
        public int RequestCaeCalls { get; private set; }
        public List<PlatformCaeRequest> Requests { get; } = [];

        public Task<long> GetLastAuthorizedNumberAsync(
            string issuerCuit,
            int ptoVta,
            int cbteTipo,
            CancellationToken cancellationToken = default)
        {
            GetLastAuthorizedCalls++;
            return Task.FromResult(0L);
        }

        public async Task<PlatformCaeRequestResult> RequestCaeAsync(
            PlatformCaeRequest request,
            CancellationToken cancellationToken = default)
        {
            RequestCaeCalls++;
            Requests.Add(request);
            _requestStarted.TrySetResult();
            if (BlockRequests)
                await _release.Task.WaitAsync(cancellationToken);
            if (FailRequests)
                throw new HttpRequestException("gateway down");
            return new PlatformCaeRequestResult(
                PlatformCaeOutcome.Authorized,
                "12345678901234",
                new DateOnly(2026, 11, 16),
                "A",
                null);
        }

        public Task<PlatformComprobanteConsultResult?> ConsultComprobanteAsync(
            string issuerCuit,
            int ptoVta,
            int cbteTipo,
            long cbteNro,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<PlatformComprobanteConsultResult?>(null);

        public Task WaitUntilRequestStartedAsync(TimeSpan timeout) =>
            _requestStarted.Task.WaitAsync(timeout);

        public void ReleaseBlockedRequests() => _release.TrySetResult();
    }
}
