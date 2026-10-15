using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.ValueObjects;
using ArggonStores.Shared.Store;

namespace ArggonStores.Tests.Domain;

public class StoreFiscalDataTests
{
    [Theory]
    [InlineData("20123456786")]
    [InlineData("20-12345678-6")]
    [InlineData("30712345671")]
    [InlineData("27253819133")]
    public void Cuit_ValidCheckDigit_IsAccepted(string value)
    {
        Assert.True(Cuit.IsValid(value));
        Assert.True(CuitRules.IsValid(value)); // Web mirror agrees
    }

    [Theory]
    [InlineData("20123456787")]   // wrong check digit
    [InlineData("2012345678")]    // 10 digits
    [InlineData("201234567861")]  // 12 digits
    [InlineData("20A23456786")]   // non-digit
    [InlineData("")]
    [InlineData(null)]
    public void Cuit_Invalid_IsRejected(string? value)
    {
        Assert.False(Cuit.IsValid(value));
        Assert.False(CuitRules.IsValid(value));
    }

    [Fact]
    public void UpdateFiscalData_StoresNormalizedCuit_AndRejectsInvalid()
    {
        var store = NewStore();
        store.UpdateFiscalData("20-12345678-6", "Almacén Don Gonzalo SRL", IvaCondition.Monotributo, "901-123456-7", new DateOnly(2020, 3, 1));

        Assert.Equal("20123456786", store.Cuit);
        Assert.Equal(IvaCondition.Monotributo, store.IvaCondition);
        Assert.Throws<DomainValidationException>(() => store.UpdateFiscalData("20123456787", null, null, null, null));
        Assert.Equal("20123456786", store.Cuit);
    }

    [Fact]
    public void UpdateFiscalData_NullKeeps_EmptyClears()
    {
        var store = NewStore();
        store.UpdateFiscalData("20123456786", "Razón", IvaCondition.Exento, "IIBB", new DateOnly(2020, 1, 2));

        store.UpdateFiscalData(null, null, null, null, null);
        Assert.Equal("20123456786", store.Cuit);

        store.UpdateFiscalData("", "", null, "", null, clearIvaCondition: true, clearActivityStartDate: true);
        Assert.Null(store.Cuit);
        Assert.Null(store.LegalName);
        Assert.Null(store.GrossIncomeNumber);
        Assert.Null(store.IvaCondition);
        Assert.Null(store.ActivityStartDate);
    }

    [Fact]
    public void ReceiptIssuerLines_PrintOnlyTheDataThatIsSet_NeverTheSubdomain()
    {
        var store = NewStore();
        var lines = ReceiptIssuerLines.Build(store);
        Assert.DoesNotContain(lines, l => l.Contains("CUIT") || l.Contains("RNC") || l.Contains("principal"));

        store.UpdateFiscalData("20123456786", "Almacén Don Gonzalo SRL", IvaCondition.ResponsableInscripto, "901-123456-7", new DateOnly(2020, 3, 1));
        lines = ReceiptIssuerLines.Build(store);

        Assert.Contains("Almacén Don Gonzalo SRL", lines);
        Assert.Contains("CUIT: 20-12345678-6", lines);
        Assert.Contains("Ing. Brutos: 901-123456-7", lines);
        Assert.Contains("IVA Responsable Inscripto", lines);
        Assert.Contains("Inicio de actividades: 01/03/2020", lines);
        Assert.Equal("DOCUMENTO NO VÁLIDO COMO FACTURA", ReceiptIssuerLines.NonFiscalLegend);
    }

    [Theory]
    [InlineData(IvaCondition.ResponsableInscripto, IvaConditions.ResponsableInscripto)]
    [InlineData(IvaCondition.Exento, IvaConditions.Exento)]
    [InlineData(IvaCondition.Monotributo, IvaConditions.Monotributo)]
    [InlineData(IvaCondition.NoResponsable, IvaConditions.NoResponsable)]
    public void IvaCondition_DtoValuesAndLabels_MatchTheDomain(IvaCondition domain, string dto)
    {
        Assert.Equal(dto, domain.ToString());
        Assert.Equal(ReceiptIssuerLines.IvaLegend(domain), IvaConditions.LabelFor(dto));
    }

    private static Store NewStore() => new(
        Guid.NewGuid(), "Tienda Principal", "Av. Siempre Viva 742", null, null, null, null, null, null, "principal", DateTime.UtcNow);
}
