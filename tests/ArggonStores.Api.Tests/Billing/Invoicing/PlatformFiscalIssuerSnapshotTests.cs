using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Tests.Billing.Sandbox;

namespace ArggonStores.Tests.Billing.Invoicing;

public class PlatformFiscalIssuerSnapshotTests
{
    [Fact]
    public void Create_MonotributoFacturaC_SelectsManualPointOfSale_ByDefaultMode()
    {
        var issuer = PlatformFiscalIssuerSnapshot.Create(
            id: Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
            code: "gonzalo-monotributo",
            cuit: "20-12345678-6",
            legalName: "Gonzalo Test",
            ivaCondition: PlatformIssuerIvaCondition.Monotributo,
            defaultInvoiceLetter: "C",
            defaultCbteTipo: PlatformFacturaCMoney.FacturaCCbteTipo,
            defaultCreditNoteCbteTipo: PlatformFacturaCMoney.NotaCreditoCCbteTipo,
            manualPointOfSale: 1,
            automatedRecePointOfSale: 2,
            environment: PlatformFiscalEnvironment.Homologacion,
            issuingMode: PlatformIssuingMode.ManualComprobantesEnLinea,
            keyVaultCertName: null,
            keyVaultCertVersion: null,
            isActive: true);

        Assert.Equal("20123456786", issuer.Cuit);
        Assert.Equal(1, issuer.ActivePointOfSale);
        Assert.Equal("C", issuer.DefaultInvoiceLetter);
        Assert.Equal(11, issuer.DefaultCbteTipo);
        Assert.Equal(13, issuer.DefaultCreditNoteCbteTipo);
    }

    [Fact]
    public void Create_AutomatedRece_RequiresPinnedCert_AndDistinctPtoVta()
    {
        Assert.Throws<ArgumentException>(() => PlatformFiscalIssuerSnapshot.Create(
            Guid.NewGuid(), "x", "20123456786", "Name",
            PlatformIssuerIvaCondition.Monotributo, "C", 11, 13,
            manualPointOfSale: 1, automatedRecePointOfSale: 1,
            PlatformFiscalEnvironment.Homologacion, PlatformIssuingMode.ManualComprobantesEnLinea,
            null, null, true));

        Assert.Throws<ArgumentException>(() => PlatformFiscalIssuerSnapshot.Create(
            Guid.NewGuid(), "x", "20123456786", "Name",
            PlatformIssuerIvaCondition.Monotributo, "C", 11, 13,
            1, 2, PlatformFiscalEnvironment.Homologacion, PlatformIssuingMode.AutomatedRece,
            null, null, true));

        var issuer = PlatformFiscalIssuerSnapshot.Create(
            Guid.NewGuid(), "x", "20123456786", "Name",
            PlatformIssuerIvaCondition.Monotributo, "C", 11, 13,
            1, 2, PlatformFiscalEnvironment.Homologacion, PlatformIssuingMode.AutomatedRece,
            "platform-arca-issuer-homolog", "v1", true);
        Assert.Equal(2, issuer.ActivePointOfSale);
    }

    [Fact]
    public async Task Resolver_ModeSwitch_ReturnsActivePerEnvironment()
    {
        var resolver = new FakePlatformFiscalIssuerResolver();
        var homolog = PlatformFiscalIssuerSnapshot.Create(
            Guid.NewGuid(), "homolog", "20123456786", "Homolog",
            PlatformIssuerIvaCondition.Monotributo, "C", 11, 13,
            1, 2, PlatformFiscalEnvironment.Homologacion, PlatformIssuingMode.ManualComprobantesEnLinea,
            null, null, true);
        resolver.SetActive(homolog);

        Assert.Null(await resolver.GetActiveAsync(PlatformFiscalEnvironment.Production));
        Assert.Equal(homolog.Id, (await resolver.GetActiveAsync(PlatformFiscalEnvironment.Homologacion))!.Id);

        var switched = homolog with
        {
            IssuingMode = PlatformIssuingMode.AutomatedRece,
            KeyVaultCertName = "c",
            KeyVaultCertVersion = "1",
        };
        Assert.Equal(2, switched.ActivePointOfSale);
    }
}
