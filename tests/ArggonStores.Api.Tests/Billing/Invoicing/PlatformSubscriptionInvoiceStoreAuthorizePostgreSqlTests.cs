using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Fiscal;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Billing.Invoicing;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>
/// #1256 M1: real store sanitize + DEFINER write of PdfBlobUri / Arca*Xml, and second authorize refuse.
/// </summary>
public class PlatformSubscriptionInvoiceStoreAuthorizePostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceStoreAuthorizePostgreSqlTests>>,
        IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("974e0001-0000-4000-8000-000000000001");
    private static readonly Guid IssuerId = Guid.Parse("974e0002-0000-4000-8000-000000000002");
    private static readonly DateTime Now = new(2026, 11, 9, 15, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceStoreAuthorizePostgreSqlTests> _fixture;

    public PlatformSubscriptionInvoiceStoreAuthorizePostgreSqlTests(
        PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceStoreAuthorizePostgreSqlTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var db = _fixture.CreateContext();
        if (!await db.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            db.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m,
                isSelfServe: true, Now));
        }

        var store = new Store(StoreId, "Store Auth XML", "1 St", null, null, null, null, null, null, "auth-xml-974", Now);
        store.UpdateFiscalData("20111111112", "Store Auth XML SA", IvaCondition.Monotributo, null, null);
        db.Stores.Add(store);
        db.StoreSubscriptions.Add(StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0));
        db.PlatformFiscalIssuers.Add(PlatformFiscalIssuer.Create(
            code: "auth-xml-issuer",
            cuit: "20111111112",
            legalName: "Auth XML Issuer",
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

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task MarkAuthorizedAsync_SanitizesXml_PersistsPdfUri_AndSecondAuthorizeFails()
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        Guid invoiceId;
        await using (var db = _fixture.CreateContext(tenant))
        {
            using (tenant.RunAs(StoreId, "seed-auth-xml"))
            {
                var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
                var charge = SubscriptionCharge.CreateApproved(
                    StoreId, sub.Id, SubscriptionPlan.SeedIds.B0, 500.00m, "pay-auth-xml-1", Now);
                db.SubscriptionCharges.Add(charge);
                var hook = SubscriptionInvoiceHook.CreatePending(StoreId, sub.Id, "pay-auth-xml-1", 500.00m, Now);
                db.SubscriptionInvoiceHooks.Add(hook);
                await db.SaveChangesAsync();

                var fyEnd = new DateOnly(2026, 12, 31);
                var inv = PlatformSubscriptionInvoice.CreatePending(
                    StoreId, sub.Id, charge.Id, hook.Id, "pay-auth-xml-1", IssuerId, "Homologacion",
                    "80", "20111111112", "Buyer SA", "Monotributo", 500.00m,
                    "AutomatedRece", fyEnd, FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10), Now,
                    PlatformSubscriptionInvoiceStatus.PendingManual);
                inv.AssignNumber(11, 2, 42, Now);
                db.PlatformSubscriptionInvoices.Add(inv);
                await db.SaveChangesAsync();
                invoiceId = inv.Id;
            }
        }

        var dirtyRequest =
            "<FECAESolicitar><Token>WSAA-TOKEN-SECRET</Token><Sign>WSAA-SIGN-SECRET</Sign>"
            + "<FeCAEReq><FeCabReq><CantReg>1</CantReg><PtoVta>2</PtoVta><CbteTipo>11</CbteTipo></FeCabReq>"
            + "<FeDetReq><FECAEDetRequest><DocNro>20111111112</DocNro>"
            + "<CbteDesde>42</CbteDesde><CbteHasta>42</CbteHasta><ImpTotal>500.00</ImpTotal>"
            + "</FECAEDetRequest></FeDetReq></FeCAEReq></FECAESolicitar>";
        var dirtyResponse =
            "<FECAESolicitarResponse><FECAESolicitarResult>"
            + "<FeCabResp><PtoVta>2</PtoVta><CbteTipo>11</CbteTipo><Resultado>A</Resultado></FeCabResp>"
            + "<FeDetResp><FECAEDetResponse><DocNro>20111111112</DocNro>"
            + "<CbteDesde>42</CbteDesde><CbteHasta>42</CbteHasta><Resultado>A</Resultado>"
            + "<CAE>12345678901234</CAE><CAEFchVto>20261116</CAEFchVto>"
            + "<Token>WSAA-TOKEN-SECRET</Token><Sign>WSAA-SIGN-SECRET</Sign>"
            + "</FECAEDetResponse></FeDetResp></FECAESolicitarResult></FECAESolicitarResponse>";
        var pdfUri = $"memory://platform-invoices/{invoiceId:D}.pdf";

        await using (var db = _fixture.CreateContext(tenant))
        {
            var store = new PlatformSubscriptionInvoiceStore(db, receptors: null!, conditions: null!, receptorOptions: null!, timeProvider: new FakeTimeProvider(Now));
            using (tenant.RunAs(StoreId, "mark-auth-xml"))
            {
                await store.MarkAuthorizedAsync(
                    invoiceId,
                    new PlatformInvoiceAuthorization(
                        Cae: "12345678901234",
                        CaeFchVto: new DateOnly(2026, 11, 16),
                        CbteFch: new DateOnly(2026, 11, 9),
                        QrJson: """{"ver":1}""",
                        QrUrl: "https://www.arca.gob.ar/fe/qr/?p=abc",
                        ArcaResultCode: "A",
                        Observations: null,
                        PdfBlobUri: pdfUri,
                        ArcaRequestXml: dirtyRequest,
                        ArcaResponseXml: dirtyResponse));
            }
        }

        await using (var db = _fixture.CreateContext(tenant))
        {
            using (tenant.RunAs(StoreId, "read-auth-xml"))
            {
                var row = await db.PlatformSubscriptionInvoices.AsNoTracking()
                    .SingleAsync(i => i.Id == invoiceId);
                Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, row.Status);
                Assert.Equal("12345678901234", row.Cae);
                Assert.Equal(pdfUri, row.PdfBlobUri);
                Assert.False(string.IsNullOrWhiteSpace(row.ArcaRequestXml));
                Assert.False(string.IsNullOrWhiteSpace(row.ArcaResponseXml));
                Assert.False(ArcaXmlSanitizer.ContainsSecretTags(row.ArcaRequestXml));
                Assert.False(ArcaXmlSanitizer.ContainsSecretTags(row.ArcaResponseXml));
                Assert.DoesNotContain("WSAA-TOKEN-SECRET", row.ArcaRequestXml!, StringComparison.Ordinal);
                Assert.DoesNotContain("WSAA-SIGN-SECRET", row.ArcaResponseXml!, StringComparison.Ordinal);
                Assert.Contains("FECAESolicitar", row.ArcaRequestXml!, StringComparison.Ordinal);
                Assert.Contains("CAE", row.ArcaResponseXml!, StringComparison.Ordinal);
            }
        }

        // Second authorize must fail (DEFINER P0002 / refuse already-Authorized).
        await using (var db = _fixture.CreateContext(tenant))
        {
            var store = new PlatformSubscriptionInvoiceStore(db, receptors: null!, conditions: null!, receptorOptions: null!, timeProvider: new FakeTimeProvider(Now));
            using (tenant.RunAs(StoreId, "mark-auth-xml-2"))
            {
                var ex = await Assert.ThrowsAnyAsync<Exception>(() => store.MarkAuthorizedAsync(
                    invoiceId,
                    new PlatformInvoiceAuthorization(
                        Cae: "99999999999999",
                        CaeFchVto: new DateOnly(2026, 12, 1),
                        CbteFch: new DateOnly(2026, 11, 9),
                        QrJson: "{}",
                        QrUrl: "https://evil.example/qr",
                        ArcaResultCode: "A",
                        Observations: null,
                        PdfBlobUri: "memory://other.pdf",
                        ArcaRequestXml: "<a/>",
                        ArcaResponseXml: "<b/>")));
                Assert.True(
                    ex is PostgresException pg && pg.SqlState == "P0002"
                    || ex.InnerException is PostgresException ipg && ipg.SqlState == "P0002"
                    || ex.Message.Contains("P0002", StringComparison.Ordinal)
                    || ex.Message.Contains("mark_authorized", StringComparison.OrdinalIgnoreCase),
                    $"Expected DEFINER refuse, got: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    [Fact]
    public async Task MarkAuthorizedAsync_UnsanitizableXml_SoftFailsToNull_KeepsCae()
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        Guid invoiceId;
        await using (var db = _fixture.CreateContext(tenant))
        {
            using (tenant.RunAs(StoreId, "seed-auth-null"))
            {
                var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
                var charge = SubscriptionCharge.CreateApproved(
                    StoreId, sub.Id, SubscriptionPlan.SeedIds.B0, 500.00m, "pay-auth-null-1", Now);
                db.SubscriptionCharges.Add(charge);
                var hook = SubscriptionInvoiceHook.CreatePending(StoreId, sub.Id, "pay-auth-null-1", 500.00m, Now);
                db.SubscriptionInvoiceHooks.Add(hook);
                await db.SaveChangesAsync();

                var fyEnd = new DateOnly(2026, 12, 31);
                var inv = PlatformSubscriptionInvoice.CreatePending(
                    StoreId, sub.Id, charge.Id, hook.Id, "pay-auth-null-1", IssuerId, "Homologacion",
                    "80", "20111111112", "Buyer SA", "Monotributo", 500.00m,
                    "AutomatedRece", fyEnd, FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10), Now,
                    PlatformSubscriptionInvoiceStatus.PendingManual);
                inv.AssignNumber(11, 2, 43, Now);
                db.PlatformSubscriptionInvoices.Add(inv);
                await db.SaveChangesAsync();
                invoiceId = inv.Id;
            }
        }

        // Residual Token markup in a text node cannot be stripped — store must write null, not throw.
        var unsanitizable = "<root><Note>&lt;Token&gt;SECRET&lt;/Token&gt;</Note></root>";
        var logger = new StoreListLogger();
        await using (var db = _fixture.CreateContext(tenant))
        {
            var store = new PlatformSubscriptionInvoiceStore(db, receptors: null!, conditions: null!, receptorOptions: null!, timeProvider: new FakeTimeProvider(Now), logger: logger);
            using (tenant.RunAs(StoreId, "mark-auth-null"))
            {
                await store.MarkAuthorizedAsync(
                    invoiceId,
                    new PlatformInvoiceAuthorization(
                        Cae: "12345678901234",
                        CaeFchVto: new DateOnly(2026, 11, 16),
                        CbteFch: new DateOnly(2026, 11, 9),
                        QrJson: """{"ver":1}""",
                        QrUrl: "https://www.arca.gob.ar/fe/qr/?p=abc",
                        ArcaResultCode: "A",
                        Observations: "ARCA-OBS",
                        PdfBlobUri: $"memory://platform-invoices/{invoiceId:D}.pdf",
                        ArcaRequestXml: unsanitizable,
                        ArcaResponseXml: unsanitizable));
            }
        }

        await using (var db = _fixture.CreateContext(tenant))
        {
            using (tenant.RunAs(StoreId, "read-auth-null"))
            {
                var row = await db.PlatformSubscriptionInvoices.AsNoTracking()
                    .SingleAsync(i => i.Id == invoiceId);
                Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, row.Status);
                Assert.Equal("12345678901234", row.Cae);
                Assert.Null(row.ArcaRequestXml);
                Assert.Null(row.ArcaResponseXml);
                Assert.Equal("ARCA-OBS", row.Observations);
            }
        }

        Assert.Contains(logger.Entries, e =>
            e.Level == LogLevel.Warning
            && e.Message.Contains("store-side sanitize failed", StringComparison.Ordinal));
        Assert.DoesNotContain(logger.Entries, e => e.Message.Contains("SECRET", StringComparison.Ordinal));
    }

    private sealed class StoreListLogger : ILogger<PlatformSubscriptionInvoiceStore>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
