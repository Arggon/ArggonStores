using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Billing.Invoicing;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>
/// Data MEDIUM: GetLastAuthorizedCbteFch is per issuer + environment + PtoVta + CbteTipo
/// (AFIP error 10016), so a later Homologación row or another issuer must be ignored.
/// </summary>
public class PlatformSubscriptionInvoiceStorePostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceStorePostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("974a0001-0000-4000-8000-000000000001");
    private static readonly Guid SubscriptionId = Guid.Parse("974a0002-0000-4000-8000-000000000002");
    private static readonly Guid IssuerA = Guid.Parse("974a0003-0000-4000-8000-00000000000a");
    private static readonly Guid IssuerB = Guid.Parse("974a0004-0000-4000-8000-00000000000b");
    private static readonly DateTime Now = new(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc);
    private const int PtoVta = 1;
    private const int CbteTipo = 11;

    private readonly PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceStorePostgreSqlTests> _fixture;

    public PlatformSubscriptionInvoiceStorePostgreSqlTests(
        PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceStorePostgreSqlTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var db = _fixture.CreateContext();
        if (!await db.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            db.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m, isSelfServe: true, Now));
        }

        var store = new Store(StoreId, "CbteFch Store", "1 Window St", null, null, null, null, null, null, "cbtefch-974", Now);
        db.Stores.Add(store);

        var subscription = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.Id))!.SetValue(subscription, SubscriptionId);
        db.StoreSubscriptions.Add(subscription);

        db.PlatformFiscalIssuers.Add(PlatformFiscalIssuer.Create(
            code: "cbtefch-issuer-a",
            cuit: "20111111112",
            legalName: "Issuer A",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: CbteTipo,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: PtoVta,
            automatedRecePointOfSale: 2,
            environment: "Production",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: Now,
            isActive: true,
            id: IssuerA));
        db.PlatformFiscalIssuers.Add(PlatformFiscalIssuer.Create(
            code: "cbtefch-issuer-b",
            cuit: "20333333339",
            legalName: "Issuer B",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: CbteTipo,
            defaultCreditNoteCbteTipo: 13,
            manualPointOfSale: PtoVta,
            automatedRecePointOfSale: 2,
            environment: "Production",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: Now,
            isActive: false,
            id: IssuerB));

        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GetLastAuthorizedCbteFch_IgnoresOtherIssuerAndEnvironment()
    {
        await SeedAuthorizedAsync(
            paymentId: "pay-a-prod-early",
            issuerId: IssuerA,
            environment: "Production",
            cbteFch: new DateOnly(2026, 11, 8),
            cbteNro: 1);
        await SeedAuthorizedAsync(
            paymentId: "pay-a-prod-match",
            issuerId: IssuerA,
            environment: "Production",
            cbteFch: new DateOnly(2026, 11, 10),
            cbteNro: 2);
        await SeedAuthorizedAsync(
            paymentId: "pay-a-homo-later",
            issuerId: IssuerA,
            environment: "Homologacion",
            cbteFch: new DateOnly(2026, 11, 20),
            cbteNro: 3);
        await SeedAuthorizedAsync(
            paymentId: "pay-b-prod-later",
            issuerId: IssuerB,
            environment: "Production",
            cbteFch: new DateOnly(2026, 11, 25),
            cbteNro: 4);

        await using var db = _fixture.CreateContext();
        var store = new PlatformSubscriptionInvoiceStore(
            db,
            receptors: null!,
            conditions: null!,
            receptorOptions: null!);

        var last = await store.GetLastAuthorizedCbteFchAsync(IssuerA, "Production", PtoVta, CbteTipo);
        Assert.Equal(new DateOnly(2026, 11, 10), last);
    }

    private async Task SeedAuthorizedAsync(
        string paymentId, Guid issuerId, string environment, DateOnly cbteFch, long cbteNro)
    {
        await using var db = _fixture.CreateContext();
        var charge = SubscriptionCharge.CreateApproved(
            StoreId, SubscriptionId, SubscriptionPlan.SeedIds.B0, 19999m, paymentId, Now);
        db.SubscriptionCharges.Add(charge);
        var hook = SubscriptionInvoiceHook.CreatePending(StoreId, SubscriptionId, paymentId, 19999m, Now);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();

        var invoice = PlatformSubscriptionInvoice.CreatePending(
            StoreId,
            SubscriptionId,
            charge.Id,
            hook.Id,
            paymentId,
            issuerId,
            environment,
            receiverDocTipo: "80",
            receiverDocNro: "20111111112",
            receiverName: "Ana Pérez",
            receiverIvaCondition: "Monotributo",
            amountArs: 19999m,
            issuingMode: "ManualComprobantesEnLinea",
            fiscalYearEnd: new DateOnly(2026, 12, 31),
            retainUntil: new DateOnly(2036, 12, 31),
            utcNow: Now);
        invoice.AssignNumber(CbteTipo, PtoVta, cbteNro, Now);
        invoice.MarkAuthorized(
            cae: "61111111111111",
            caeFchVto: cbteFch.AddDays(10),
            cbteFch: cbteFch,
            qrJson: null,
            qrUrl: null,
            utcNow: Now);
        db.PlatformSubscriptionInvoices.Add(invoice);
        await db.SaveChangesAsync();
    }
}
