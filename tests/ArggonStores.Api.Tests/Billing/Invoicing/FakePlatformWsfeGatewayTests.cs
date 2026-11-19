using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Tests.Billing.Sandbox;

namespace ArggonStores.Tests.Billing.Invoicing;

public class FakePlatformWsfeGatewayTests
{
    private const string IssuerCuit = "20123456786";
    private const int PtoVta = 2;
    private const int CbteTipo = PlatformFacturaCMoney.FacturaCCbteTipo;

    private static PlatformCaeRequest Req(long nro, decimal amount = 1000.00m) => new(
        IssuerCuit: IssuerCuit,
        PtoVta: PtoVta,
        CbteTipo: CbteTipo,
        CbteNro: nro,
        CbteFch: new DateOnly(2026, 11, 3),
        ImpTotal: amount,
        Currency: PlatformFacturaCMoney.ArsCurrencyCode,
        Concepto: PlatformFacturaCMoney.ConceptoServicios,
        FchServDesde: new DateOnly(2026, 10, 1),
        FchServHasta: new DateOnly(2026, 10, 31),
        FchVtoPago: new DateOnly(2026, 11, 3),
        ReceiverDocTipo: PlatformFacturaCMoney.ReceiverDocTipoCuit,
        ReceiverDocNro: 30712345671L,
        AssociatedOriginal: null,
        CondicionIvaReceptorId: 91);

    [Fact]
    public async Task Authorize_ThenDuplicateNumber_Conflicts()
    {
        var gw = new FakePlatformWsfeGateway();
        gw.SeedLastAuthorized(IssuerCuit, PtoVta, CbteTipo, 10);

        var last = await gw.GetLastAuthorizedNumberAsync(IssuerCuit, PtoVta, CbteTipo);
        Assert.Equal(11, last + 1);

        var ok = await gw.RequestCaeAsync(Req(11));
        Assert.Equal(PlatformCaeOutcome.Authorized, ok.Outcome);
        Assert.Equal(14, ok.Cae!.Length);

        var dup = await gw.RequestCaeAsync(Req(11));
        Assert.Equal(PlatformCaeOutcome.Rejected, dup.Outcome);
        Assert.Equal("DUPLICATE_NUMBER", dup.ResultCode);
    }

    [Fact]
    public async Task Reject_DoesNotConsumeNumber_NextChargeReusesSameNext()
    {
        var gw = new FakePlatformWsfeGateway();
        gw.SeedLastAuthorized(IssuerCuit, PtoVta, CbteTipo, 5);
        gw.ScriptNextOutcome(PlatformCaeOutcome.Rejected, "obs");

        var rejected = await gw.RequestCaeAsync(Req(6));
        Assert.Equal(PlatformCaeOutcome.Rejected, rejected.Outcome);

        var last = await gw.GetLastAuthorizedNumberAsync(IssuerCuit, PtoVta, CbteTipo);
        Assert.Equal(5, last); // unchanged — R releases number

        var ok = await gw.RequestCaeAsync(Req(6));
        Assert.Equal(PlatformCaeOutcome.Authorized, ok.Outcome);
        Assert.Equal(6, await gw.GetLastAuthorizedNumberAsync(IssuerCuit, PtoVta, CbteTipo));
    }

    [Fact]
    public async Task Timeout_ThenConsult_AdoptsCae()
    {
        var gw = new FakePlatformWsfeGateway();
        gw.SeedLastAuthorized(IssuerCuit, PtoVta, CbteTipo, 0);
        gw.ScriptTimeoutThenConsultAdopts(cae: "99999999999999", caeVto: new DateOnly(2026, 11, 13));

        var unknown = await gw.RequestCaeAsync(Req(1));
        Assert.Equal(PlatformCaeOutcome.Unknown, unknown.Outcome);

        var consult = await gw.ConsultComprobanteAsync(IssuerCuit, PtoVta, CbteTipo, 1);
        Assert.NotNull(consult);
        Assert.True(consult!.IsAuthorized);
        Assert.Equal("99999999999999", consult.Cae);
        Assert.Equal(new DateOnly(2026, 11, 13), consult.CaeFchVto);
    }

    [Fact]
    public async Task FacturaC_Money_Rejects_NonTwoDecimalArs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PlatformFacturaCMoney.MapFacturaC(10.001m));
        var mapped = PlatformFacturaCMoney.MapFacturaC(2500.50m);
        Assert.Equal(2500.50m, mapped.ImpTotal);
        Assert.Equal(2500.50m, mapped.ImpNeto);
        Assert.Equal(0m, mapped.ImpIva);
        Assert.Equal(0m, mapped.ImpTrib);

        var gw = new FakePlatformWsfeGateway();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => gw.RequestCaeAsync(Req(1, 1.001m)));
    }

    [Fact]
    public void FacturaC_Money_Rejects_Zero_And_Negative_Amounts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PlatformFacturaCMoney.EnsureArsAmount(0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlatformFacturaCMoney.MapFacturaC(0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlatformFacturaCMoney.EnsureArsAmount(-0.01m));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlatformFacturaCMoney.MapFacturaC(-1m));
    }
}
