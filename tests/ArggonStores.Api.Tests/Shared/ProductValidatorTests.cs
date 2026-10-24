using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Products;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Shared;

/// <summary>#854: the shared catalog-product rules used by the API and the product form.</summary>
public class ProductValidatorTests
{
    private static IReadOnlyList<ProductValidationError> Valid(
        string? name = "Yerba", string? description = null, string? barcode = null,
        string? unitType = "Unit", decimal taxRate = 0.21m) =>
        ProductValidator.Validate(name, description, barcode, unitType, taxRate);

    [Fact]
    public void UnitTypes_MatchTheDomainEnum() =>
        Assert.Equal(Enum.GetNames<UnitType>(), ProductValidator.UnitTypes);

    // Reviewer low: derive the column sizes from the EF model, not hard-coded numbers, so a
    // migration that changes a column fails here until the validator follows.
    [Fact]
    public void Limits_MatchTheEfModelColumns()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql("Host=localhost;Database=model-only")
            .Options;
        using var context = new PosDbContext(options);
        var product = context.Model.FindEntityType(typeof(Product))!;

        Assert.Equal(product.FindProperty(nameof(Product.Name))!.GetMaxLength(), ProductValidator.NameMaxLength);
        Assert.Equal(product.FindProperty(nameof(Product.Description))!.GetMaxLength(), ProductValidator.DescriptionMaxLength);
        Assert.Equal(product.FindProperty(nameof(Product.Barcode))!.GetMaxLength(), ProductValidator.BarcodeMaxLength);
    }

    [Fact]
    public void Messages_AreSpanish_AndSayHowToFix()
    {
        var errors = Valid(name: " ", description: new string('d', 1001), barcode: new string('1', 51), unitType: "Box");
        Assert.Equal("Ingresá el nombre del producto.", errors.Single(e => e.Field == ProductField.Name).Message);
        Assert.Equal("La descripción puede tener hasta 1000 caracteres. Acortala.", errors.Single(e => e.Field == ProductField.Description).Message);
        Assert.Equal("El código de barras puede tener hasta 50 caracteres. Revisá que esté bien copiado.", errors.Single(e => e.Field == ProductField.Barcode).Message);
        Assert.Equal("Elegí Unidad o Peso.", errors.Single(e => e.Field == ProductField.UnitType).Message);
    }

    [Fact]
    public void ValidProduct_AtEveryLimit_HasNoErrors() =>
        Assert.Empty(Valid(new string('n', 200), new string('d', 1000), new string('1', 50), "weight", 1m));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankName_IsRequired(string? name) =>
        Assert.Contains(Valid(name: name), e => e.Field == ProductField.Name && e.Code == ProductValidationCode.Required);

    [Fact]
    public void OverlongFields_AreRejected()
    {
        var errors = Valid(new string('n', 201), new string('d', 1001), new string('1', 51));
        Assert.Contains(errors, e => e.Field == ProductField.Name && e.Code == ProductValidationCode.TooLong);
        Assert.Contains(errors, e => e.Field == ProductField.Description && e.Code == ProductValidationCode.TooLong);
        Assert.Contains(errors, e => e.Field == ProductField.Barcode && e.Code == ProductValidationCode.TooLong);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Box")]
    [InlineData("1")]   // Enum.Parse would accept this as Weight
    [InlineData("7")]   // ...and this as an undefined value
    public void UndefinedUnitType_IsRejected(string? unitType) =>
        Assert.Contains(Valid(unitType: unitType), e => e.Field == ProductField.UnitType);

    [Theory]
    [InlineData("unit", "Unit")]
    [InlineData(" WEIGHT ", "Weight")]
    public void UnitType_IsCaseInsensitive_AndNormalizes(string input, string expected)
    {
        Assert.True(ProductValidator.IsDefinedUnitType(input));
        Assert.Equal(expected, ProductValidator.NormalizeUnitType(input));
    }

    [Theory]
    [InlineData(-0.01, ProductValidationCode.OutOfRange)]
    [InlineData(21, ProductValidationCode.OutOfRange)]
    [InlineData(0.00005, ProductValidationCode.TooPrecise)]
    public void InvalidTaxRate_IsRejected(decimal taxRate, ProductValidationCode code) =>
        Assert.Contains(Valid(taxRate: taxRate), e => e.Field == ProductField.TaxRate && e.Code == code);

    [Fact]
    public void TaxRateMessages_StayBackCompatible()
    {
        Assert.Equal("Tax rate must be a fraction between 0 and 1 (0.21 = 21%).", Valid(taxRate: 2m).Single().Message);
    }
}
