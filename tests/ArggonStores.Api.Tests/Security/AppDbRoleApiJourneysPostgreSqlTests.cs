using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Api.Services;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Invoicing.Ops;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Application.Email;
using ArggonStores.Application.Retention;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Retention;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Shared.Billing;
using ArggonStores.Tests.Billing.Sandbox;
using ArggonStores.Tests.Common;
using ArggonStores.Tests.Fiscal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace ArggonStores.Tests.Security;

public sealed class AppDbRoleApiJourneysPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<AppDbRoleApiJourneysPostgreSqlTests>>
{
    private const string TenantId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    private const string Audience = "api://arggonstores-platform-admin-test";
    private const string GroupId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
    private const string ActorOid = "cccccccc-cccc-cccc-cccc-cccccccccccc";
    private static readonly string Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";

    private readonly PostgreSqlDatabaseFixture<AppDbRoleApiJourneysPostgreSqlTests> _fixture;

    public AppDbRoleApiJourneysPostgreSqlTests(
        PostgreSqlDatabaseFixture<AppDbRoleApiJourneysPostgreSqlTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task AppRole_StorePurgeJourney_MintsAuthorizationAndPurgesStoreData()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var suspendedAt = now.AddDays(-95);
        var storeId = Guid.Parse("14900001-0000-4000-8000-000000000001");

        await EnsurePlanAsync(now);
        await using (var seed = _fixture.CreateContext())
        {
            var store = new Store(storeId, "Purge Journey Store", "Calle 1", null, null, null, null, null, null, "purge-149", now);
            seed.Stores.Add(store);

            var sub = StoreSubscription.CreateTrial(storeId, suspendedAt.AddMonths(-3), SubscriptionPlan.SeedIds.B0);
            var e1 = sub.EnterAwaitingPaymentMethodEndOfTrial(suspendedAt.AddDays(-14));
            var e2 = sub.EnterReadOnly(suspendedAt.AddDays(-7));
            var e3 = sub.EnterSuspended(suspendedAt);
            seed.StoreSubscriptions.Add(sub);
            seed.StoreSubscriptionEvents.AddRange(e1, e2, e3);

            var categoryId = Guid.NewGuid();
            var productId = Guid.NewGuid();
            seed.Categories.Add(new Category { Id = categoryId, Name = "PurgeCat149" });
            seed.Products.Add(new Product(productId, "PURGE-149", "Producto 149", null, UnitType.Unit, 0m, categoryId, now, true));
            seed.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), storeId, productId, 10m, 1, now));
            await seed.SaveChangesAsync();
        }

        var seedTenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using (var seedCtx = _fixture.CreateContext(seedTenant))
        using (seedTenant.RunAs(storeId, "seed-export-149"))
        {
            var repo = new OperationalPurgeRepository(seedCtx);
            await repo.EnsurePendingAsync(storeId, suspendedAt, suspendedAt.AddDays(90));
            await repo.MarkExportCompletedAsync(
                storeId, suspendedAt, suspendedAt.AddDays(90), ActorOid, TenantId, Guid.NewGuid());
        }

        await using var factory = CreateAppRoleFactory(new Dictionary<string, string?>
        {
            ["Retention:OperationalPurgeEnabled"] = "true",
            ["Retention:OperationalPurgeDryRun"] = "false",
            ["Retention:OperationalPurgeDaysAfterSuspend"] = "90",
            ["Retention:FiscalArchiveYears"] = "10",
        });
        await AssertApiConnectedAsAppRoleAsync(factory);

        using var client = CreateAdminClient(factory);
        var mintResponse = await client.PostAsJsonAsync(
            $"/api/platform-admin/stores/{storeId:D}/operational-purge-authorizations",
            new CreateOperationalPurgeAuthorizationRequest { Reason = "issue-149-purge" });
        Assert.Equal(HttpStatusCode.Created, mintResponse.StatusCode);
        var authDto = await mintResponse.Content.ReadFromJsonAsync<OperationalPurgeAuthorizationDto>();
        Assert.NotNull(authDto);

        var scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();
        var purgeService = new OperationalPurgeService(
            scopeFactory,
            factory.Services.GetRequiredService<ILogger<OperationalPurgeService>>(),
            timeProvider: TimeProvider.System);
        await purgeService.SweepAsync(CancellationToken.None);

        var verifyTenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var verifyDb = _fixture.CreateContext(verifyTenant);
        using (verifyTenant.RunAs(storeId, "verify-purge-149"))
        {
            var state = await verifyDb.StoreOperationalPurgeStates.AsNoTracking().SingleAsync(s => s.StoreId == storeId);
            Assert.Equal(OperationalPurgeStatus.Purged, state.Status);
            Assert.Equal(authDto!.Id, state.ConsumedAuthorizationId);
            Assert.Equal(0, await verifyDb.StoreInventories.CountAsync(i => i.StoreId == storeId));
            var store = await verifyDb.Stores.AsNoTracking().SingleAsync(s => s.Id == storeId);
            Assert.False(store.IsActive);
            var authRow = await verifyDb.OperationalPurgeAuthorizations.AsNoTracking().SingleAsync(a => a.Id == authDto.Id);
            Assert.NotNull(authRow.ConsumedAt);
        }
    }

    [Fact]
    public async Task AppRole_PlatformInvoicingJourney_RequeuesHookAndAuthorizesInvoice()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow.AddHours(-2);
        var storeId = Guid.Parse("14900002-0000-4000-8000-000000000002");
        var issuerId = Guid.Parse("14900003-0000-4000-8000-000000000003");
        const string paymentId = "pay-149-invoicing";

        await EnsurePlanAsync(now);
        Guid hookId;
        await using (var seed = _fixture.CreateContext())
        {
            var store = new Store(storeId, "Invoicing Journey Store", "Calle 2", null, null, null, null, null, null, "inv-149", now);
            store.UpdateFiscalData("20111111112", "Invoicing 149 SA", IvaCondition.Monotributo, null, null);
            store.SetReceptorProfile("Monotributo", 91, 80, "20111111112", "Invoicing 149 SA", now);
            seed.Stores.Add(store);

            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            seed.StoreSubscriptions.Add(sub);
            seed.SubscriptionCharges.Add(SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 19999.00m, paymentId, now));

            var hook = SubscriptionInvoiceHook.CreatePending(storeId, sub.Id, paymentId, 19999.00m, now);
            seed.SubscriptionInvoiceHooks.Add(hook);

            seed.PlatformFiscalIssuers.Add(PlatformFiscalIssuer.Create(
                code: "issuer-149",
                cuit: "20111111112",
                legalName: "Issuer 149",
                ivaCondition: "Monotributo",
                defaultInvoiceLetter: "C",
                defaultCbteTipo: PlatformFacturaCMoney.FacturaCCbteTipo,
                defaultCreditNoteCbteTipo: PlatformFacturaCMoney.NotaCreditoCCbteTipo,
                manualPointOfSale: 1,
                automatedRecePointOfSale: 2,
                environment: "Homologacion",
                issuingMode: "AutomatedRece",
                utcNow: now,
                keyVaultCertName: "platform-arca-issuer",
                keyVaultCertVersion: "v1",
                isActive: true,
                id: issuerId));
            await seed.SaveChangesAsync();
            hookId = hook.Id;
        }

        await SubscriptionInvoiceHookSeeder.ParkNeedsReceptorAsync(
            _fixture.ConnectionString, storeId, hookId, PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, now);

        var gateway = new StubInvoicingGateway();
        await using var factory = CreateAppRoleFactory(
            new Dictionary<string, string?>
            {
                ["Billing:PlatformInvoiceOpsEnabled"] = "true",
                ["Billing:PlatformInvoicingEnabled"] = "true",
                ["Billing:PlatformInvoicingEnvironment"] = "Homologacion",
                ["Billing:PlatformInvoicingLeaseSeconds"] = "300",
                ["Billing:PlatformInvoicingGatewayTimeoutSeconds"] = "5",
                ["Billing:Receptor:ConditionSeed:0:Key"] = "Monotributo",
                ["Billing:Receptor:ConditionSeed:0:CondicionIvaReceptorId"] = "91",
            },
            services =>
            {
                services.RemoveAll<IPlatformSubscriptionInvoicingGateway>();
                services.AddSingleton<IPlatformSubscriptionInvoicingGateway>(gateway);
            });
        await AssertApiConnectedAsAppRoleAsync(factory);

        using var client = CreateAdminClient(factory);
        var listResponse = await client.GetAsync("/api/platform-admin/billing/invoice-hooks/needs-receptor");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listPayload = await listResponse.Content.ReadAsStringAsync();
        Assert.Contains(hookId.ToString("D"), listPayload, StringComparison.OrdinalIgnoreCase);

        var todayArt = PlatformCbteFchWindow.ToIssueDate(DateTime.UtcNow);
        var requeueResponse = await client.PostAsJsonAsync(
            $"/api/platform-admin/billing/invoice-hooks/{hookId:D}/requeue-with-date",
            new RequeueParkedInvoiceHookRequest { InvoiceDate = todayArt, Reason = "issue-149-requeue" });
        Assert.Equal(HttpStatusCode.OK, requeueResponse.StatusCode);

        var scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();
        var worker = new PlatformSubscriptionInvoiceService(
            scopeFactory,
            factory.Services.GetRequiredService<ILogger<PlatformSubscriptionInvoiceService>>(),
            period: TimeSpan.FromHours(1),
            timeProvider: factory.Services.GetRequiredService<TimeProvider>());
        await worker.SweepAsync(CancellationToken.None);

        Assert.Equal(1, gateway.RequestCaeCalls);

        var verifyTenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var verifyDb = _fixture.CreateContext(verifyTenant);
        using (verifyTenant.RunAs(storeId, "verify-invoice-149"))
        {
            var hook = await verifyDb.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
            Assert.Equal(SubscriptionInvoiceHookStatus.Issued, hook.Status);
            var invoice = await verifyDb.PlatformSubscriptionInvoices.AsNoTracking()
                .SingleAsync(i => i.SubscriptionInvoiceHookId == hookId);
            Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, invoice.Status);
            Assert.Equal(1L, invoice.CbteNro);
            Assert.False(string.IsNullOrWhiteSpace(invoice.Cae));
        }
    }

    [Fact]
    public async Task AppRole_ConstanciaJourney_CreatesBajaAndServesDownload()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = Guid.Parse("14900004-0000-4000-8000-000000000004");
        var managerId = Guid.Parse("14900004-0000-4000-8000-0000000000aa");

        await EnsurePlanAsync(now);
        await new TestDataBuilder()
            .WithStore(storeId, "Constancia Journey Store", "Calle 3", "const-149")
            .WithUser(managerId, "const149mgr", "Test123!", "Manager 149", UserRole.Manager, storeId)
            .SaveAsync(_fixture.ConnectionString);

        await using (var seed = _fixture.CreateContext())
        {
            var sub = StoreSubscription.CreateTrial(storeId, now.AddDays(-30), SubscriptionPlan.SeedIds.B0);
            _ = sub.ActivateFromTrialWithPeriod(now.AddDays(-20), now.AddDays(-20), now.AddDays(10));
            seed.StoreSubscriptions.Add(sub);
            await seed.SaveChangesAsync();
        }

        await using var factory = CreateAppRoleFactory(new Dictionary<string, string?>
        {
            ["Billing:SubscriptionsEnabled"] = "true",
            ["Billing:SelfServiceCancelEnabled"] = "true",
            ["Billing:ConstanciaViewEnabled"] = "true",
            ["Billing:AcuseEmailDeliveryEnabled"] = "false",
        });
        await AssertApiConnectedAsAppRoleAsync(factory);

        using var client = CreateManagerClient(factory, storeId, managerId);
        var bajaResponse = await client.PostAsJsonAsync(
            "/api/billing/subscription/baja",
            new SubscriptionCancelRequest { Note = "issue-149-baja" });
        Assert.Equal(HttpStatusCode.OK, bajaResponse.StatusCode);
        var bajaDto = await bajaResponse.Content.ReadFromJsonAsync<SubscriptionActionResultDto>();
        Assert.NotNull(bajaDto);
        Assert.False(string.IsNullOrWhiteSpace(bajaDto!.TramiteId));

        var listResponse = await client.GetAsync("/api/billing/subscription/constancias");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<List<SubscriptionConstanciaSummaryDto>>();
        Assert.NotNull(list);
        var item = Assert.Single(list!);
        Assert.Equal(bajaDto.TramiteId, item.TramiteId);

        var detailResponse = await client.GetAsync($"/api/billing/subscription/constancias/{item.Id:D}");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<SubscriptionConstanciaDetailDto>();
        Assert.NotNull(detail);
        Assert.Contains(bajaDto.TramiteId, detail!.ContentBody, StringComparison.Ordinal);

        var downloadResponse = await client.GetAsync($"/api/billing/subscription/constancias/{item.Id:D}/download");
        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
        Assert.Equal("application/pdf", downloadResponse.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await downloadResponse.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 4);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));
    }

    [Fact]
    public async Task AppRole_RefundJourney_ArrepentimientoAndSweepSettleRefund()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = Guid.Parse("14900005-0000-4000-8000-000000000005");
        var managerId = Guid.Parse("14900005-0000-4000-8000-0000000000aa");

        await EnsurePlanAsync(now);
        await new TestDataBuilder()
            .WithStore(storeId, "Refund Journey Store", "Calle 4", "refund-149")
            .WithUser(managerId, "ref149mgr", "Test123!", "Manager Ref", UserRole.Manager, storeId)
            .SaveAsync(_fixture.ConnectionString);

        Guid chargeId;
        await using (var seed = _fixture.CreateContext())
        {
            var sub = StoreSubscription.CreateTrial(storeId, now.AddDays(-10), SubscriptionPlan.SeedIds.B0);
            _ = sub.ActivateFromTrialWithPeriod(now.AddDays(-2), now.AddDays(-2), now.AddDays(28));
            seed.StoreSubscriptions.Add(sub);
            var charge = SubscriptionCharge.CreateApproved(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 19999.00m, "mp-pay-149", now.AddDays(-2));
            seed.SubscriptionCharges.Add(charge);
            await seed.SaveChangesAsync();
            chargeId = charge.Id;
        }

        var fakeMp = new FakePlatformMercadoPagoClient { NextRefundOutcome = PlatformRefundOutcome.Succeeded };
        await using var factory = CreateAppRoleFactory(
            new Dictionary<string, string?>
            {
                ["Billing:SubscriptionsEnabled"] = "true",
                ["Billing:SelfServiceCancelEnabled"] = "true",
                ["Billing:ConstanciaViewEnabled"] = "true",
                ["Billing:ArrepentimientoAutoRefundEnabled"] = "true",
                ["Billing:AcuseEmailDeliveryEnabled"] = "false",
            },
            services =>
            {
                services.RemoveAll<IPlatformMercadoPagoClient>();
                services.AddSingleton<IPlatformMercadoPagoClient>(fakeMp);
            });
        await AssertApiConnectedAsAppRoleAsync(factory);

        using var client = CreateManagerClient(factory, storeId, managerId);
        var cancelResponse = await client.PostAsJsonAsync(
            "/api/billing/subscription/arrepentimiento",
            new SubscriptionCancelRequest { Note = "issue-149-arrep" });
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            var tracker = scope.ServiceProvider.GetRequiredService<IArrepentimientoRefundTracker>();
            using (tenant.RunAsPlatform(ArrepentimientoRefundTracker.PlatformSweepReason))
            {
                var touched = await tracker.SweepAsync(CancellationToken.None);
                Assert.Equal(1, touched);
            }
        }

        Assert.Equal(1, fakeMp.RefundPaymentCalls);

        var verifyTenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var verifyDb = _fixture.CreateContext(verifyTenant);
        using (verifyTenant.RunAs(storeId, "verify-refund-149"))
        {
            var charge = await verifyDb.SubscriptionCharges.AsNoTracking().SingleAsync(c => c.Id == chargeId);
            Assert.False(charge.RefundPending);
            Assert.True(charge.NcPending);

            var attempt = await verifyDb.SubscriptionChargeRefundAttempts.AsNoTracking()
                .SingleAsync(a => a.SubscriptionChargeId == chargeId);
            Assert.Equal(SubscriptionChargeRefundAttemptStatus.Succeeded, attempt.Status);
            Assert.False(string.IsNullOrWhiteSpace(attempt.MpRefundId));

            var versions = await verifyDb.SubscriptionConstancias.AsNoTracking()
                .Where(c => c.StoreId == storeId)
                .OrderBy(c => c.Version)
                .Select(c => c.Version)
                .ToListAsync();
            Assert.Equal(new[] { 1, 2 }, versions);
        }
    }

    [Fact]
    public async Task AppRole_EmailOutcomeJourney_ReconcilesUnknownSendAndUpdatesOutcome()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = Guid.Parse("14900006-0000-4000-8000-000000000006");
        const string tramiteId = "BAJA-149-EMAIL";
        const string operationId = "op-149-email-ok";

        await EnsurePlanAsync(now);
        Guid constanciaId;
        Guid sendRecordId;
        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Email Outcome Store", "Calle 5", null, "merchant149@tienda.example",
                null, null, null, null, "email-149", now));

            var sub = StoreSubscription.CreateTrial(storeId, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
            _ = sub.ActivateFromTrialWithPeriod(now.AddDays(-10), now.AddDays(-10), now.AddDays(20));
            _ = sub.CancelByBaja(now.AddMinutes(-10));
            seed.StoreSubscriptions.Add(sub);

            var req = SubscriptionCancellationRequest.Create(
                storeId, sub.Id, SubscriptionCancelReasons.Baja, tramiteId, now.AddMinutes(-10), null, null, null);
            seed.SubscriptionCancellationRequests.Add(req);

            var body = ConstanciaTemplateKeys.EmbedMarker(SubscriptionConstancia.PlaceholderTemplateKey)
                + "\ntramiteId=" + tramiteId;
            var constancia = SubscriptionConstancia.Create(
                storeId, sub.Id, req.Id, SubscriptionCancelReasons.Baja, tramiteId,
                now.AddMinutes(-10), body, SubscriptionConstancia.PlaceholderTemplateKey, now.AddMinutes(-10));
            seed.SubscriptionConstancias.Add(constancia);

            var sendRecord = EmailSendRecord.Create(
                storeId,
                AcuseEmailTemplates.IdempotencyKeyFor(tramiteId, SubscriptionCancelReasons.Baja),
                AcuseEmailTemplates.MessageType,
                "m***@t***.example",
                EmailSendRecord.StatusUnknown,
                now.AddMinutes(-5),
                providerMessageId: operationId);
            seed.EmailSendRecords.Add(sendRecord);

            await seed.SaveChangesAsync();
            constanciaId = constancia.Id;
            sendRecordId = sendRecord.Id;
        }

        var probe = new StubEmailOperationStatusProbe(operationId);
        await using var factory = CreateAppRoleFactory(
            new Dictionary<string, string?>
            {
                ["Billing:AcuseEmailDeliveryEnabled"] = "true",
            },
            services =>
            {
                services.RemoveAll<IEmailOperationStatusProbe>();
                services.AddSingleton<IEmailOperationStatusProbe>(probe);
            });
        await AssertApiConnectedAsAppRoleAsync(factory);

        var scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();
        var reconcileService = new EmailAcuseReconcileService(
            scopeFactory,
            factory.Services.GetRequiredService<ILogger<EmailAcuseReconcileService>>(),
            timeProvider: TimeProvider.System);
        await reconcileService.SweepAsync(CancellationToken.None);

        var verifyTenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var verifyDb = _fixture.CreateContext(verifyTenant);
        using (verifyTenant.RunAs(storeId, "verify-email-149"))
        {
            var record = await verifyDb.EmailSendRecords.AsNoTracking().SingleAsync(r => r.Id == sendRecordId);
            Assert.Equal(EmailSendRecord.StatusSucceeded, record.Status);
            Assert.Equal(operationId, record.ProviderMessageId);

            var delivery = await verifyDb.SubscriptionConstanciaDeliveries.AsNoTracking()
                .SingleAsync(d => d.ConstanciaId == constanciaId
                    && d.Channel == SubscriptionConstanciaDelivery.ChannelEmail
                    && d.MessageType == SubscriptionConstanciaDelivery.MessageTypeAcuse);
            Assert.Equal(SubscriptionConstanciaDelivery.OutcomeDelivered, delivery.Outcome);
            Assert.Equal(sendRecordId, delivery.EmailSendRecordId);
        }
    }

    [Fact]
    public async Task AppRole_Negative_UngrantedPrivilegeFailsWith42501()
    {
        await _fixture.ResetDatabaseAsync();

        await using var appConn = new NpgsqlConnection(_fixture.AppRoleConnectionString);
        await appConn.OpenAsync();

        await using (var roleCmd = new NpgsqlCommand(
            """
            SELECT current_user::text,
                   pg_has_role(current_user, 'arggon_app', 'MEMBER'),
                   (SELECT rolsuper FROM pg_roles WHERE rolname = current_user);
            """, appConn))
        {
            await using var reader = await roleCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(SharedPostgreSqlContainer.AppLoginRoleName, reader.GetString(0));
            Assert.True(reader.GetBoolean(1));
            Assert.False(reader.GetBoolean(2));
        }

        foreach (var deniedSql in new[]
        {
            "TRUNCATE \"Stores\";",
            "UPDATE \"SubscriptionCharges\" SET \"AmountArs\" = 0 WHERE false;",
            "DELETE FROM \"OrderWithdrawalRequests\" WHERE false;",
            "INSERT INTO \"__EFMigrationsHistory\" VALUES ('x', 'y');",
            "CREATE TABLE denied_149 (id int);"
        })
        {
            await using var cmd = new NpgsqlCommand(deniedSql, appConn);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }

        await using var scope = await PostgreSqlTestScope.BeginAsync(_fixture.ConnectionString, useAppRole: true);
        await using var scopedDb = scope.CreateContext();
        var scopeEx = await Assert.ThrowsAsync<PostgresException>(
            () => scopedDb.Database.ExecuteSqlRawAsync("UPDATE \"SubscriptionCharges\" SET \"Status\" = \"Status\" WHERE false;"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, scopeEx.SqlState);

        await using var factory = CreateAppRoleFactory();
        await AssertApiConnectedAsAppRoleAsync(factory);
        using var diScope = factory.Services.CreateScope();
        var apiDb = diScope.ServiceProvider.GetRequiredService<PosDbContext>();
        var apiEx = await Assert.ThrowsAsync<PostgresException>(
            () => apiDb.Database.ExecuteSqlRawAsync("TRUNCATE \"Stores\";"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, apiEx.SqlState);
    }

    private IntegrationTestFactory CreateAppRoleFactory(
        IReadOnlyDictionary<string, string?>? extraConfig = null,
        Action<IServiceCollection>? configureTestServices = null)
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
        };
        if (extraConfig is not null)
        {
            foreach (var (k, v) in extraConfig)
                config[k] = v;
        }

        return new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: config,
            configureTestServices: configureTestServices,
            useAppRole: true);
    }

    private static async Task AssertApiConnectedAsAppRoleAsync(IntegrationTestFactory factory)
    {
        Assert.True(factory.UsesAppRole);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var conn = db.Database.GetDbConnection();
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT current_user::text;";
        var role = (string)(await cmd.ExecuteScalarAsync())!;
        Assert.Equal(SharedPostgreSqlContainer.AppLoginRoleName, role);
    }

    private async Task EnsurePlanAsync(DateTime now)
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
            now));
        await db.SaveChangesAsync();
    }

    private static HttpClient CreateAdminClient(IntegrationTestFactory factory)
    {
        var now = DateTime.UtcNow;
        var nbf = now.AddMinutes(-1);
        var claims = new List<Claim>
        {
            new(PlatformAdminAuthDefaults.TenantIdClaimType, TenantId),
            new(JwtRegisteredClaimNames.Sub, "platform-admin-149"),
            new("oid", ActorOid),
            new(JwtRegisteredClaimNames.Iat, Epoch(nbf), ClaimValueTypes.Integer64),
            new(PlatformAdminAuthDefaults.AuthTimeClaimType, Epoch(nbf), ClaimValueTypes.Integer64),
            new(PlatformAdminAuthDefaults.AmrClaimType, "mfa"),
            new(PlatformAdminAuthDefaults.AcrsClaimType, PlatformAdminAuthDefaults.PlaceholderAuthenticationContext),
            new(PlatformAdminAuthDefaults.GroupsClaimType, GroupId),
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(PlatformAdminAuthDefaults.TestingHmacKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            notBefore: nbf,
            expires: now.AddMinutes(10),
            signingCredentials: creds);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        return client;
    }

    private static HttpClient CreateManagerClient(IntegrationTestFactory factory, Guid storeId, Guid userId)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("StoreId", storeId.ToString("D")),
            new("UserId", userId.ToString("D")),
            new("Username", $"mgr-{userId:N}"),
            new(ClaimTypes.Role, "Manager"),
            new(JwtRegisteredClaimNames.Sub, userId.ToString("D")),
        };
        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        return client;
    }

    private static string Epoch(DateTime utc) =>
        ((long)(utc.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds).ToString();

    private sealed class StubInvoicingGateway : IPlatformSubscriptionInvoicingGateway
    {
        public int RequestCaeCalls { get; private set; }

        public Task<long> GetLastAuthorizedNumberAsync(
            string issuerCuit,
            int ptoVta,
            int cbteTipo,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(0L);

        public Task<PlatformCaeRequestResult> RequestCaeAsync(
            PlatformCaeRequest request,
            CancellationToken cancellationToken = default)
        {
            RequestCaeCalls++;
            const string cae = "12345678901234";
            var vto = new DateOnly(2026, 12, 31);
            return Task.FromResult(new PlatformCaeRequestResult(
                PlatformCaeOutcome.Authorized,
                cae,
                vto,
                "A",
                null,
                RequestXml: ArcaFecaeSolicitarResponseXml.BuildRequest(request),
                ResponseXml: ArcaFecaeSolicitarResponseXml.BuildAuthorized(request, cae, vto)));
        }

        public Task<PlatformComprobanteConsultResult?> ConsultComprobanteAsync(
            string issuerCuit,
            int ptoVta,
            int cbteTipo,
            long cbteNro,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<PlatformComprobanteConsultResult?>(null);
    }

    private sealed class StubEmailOperationStatusProbe : IEmailOperationStatusProbe
    {
        private readonly string _expectedOperationId;

        public StubEmailOperationStatusProbe(string expectedOperationId) =>
            _expectedOperationId = expectedOperationId;

        public Task<EmailSendResult> ProbeAsync(string operationId, CancellationToken cancellationToken = default)
        {
            if (string.Equals(operationId, _expectedOperationId, StringComparison.Ordinal))
            {
                return Task.FromResult(EmailSendResult.Ok(operationId));
            }

            return Task.FromResult(EmailSendResult.Fail("unexpected-op"));
        }
    }
}
