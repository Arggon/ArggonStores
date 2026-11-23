namespace ArggonStores.Shared.Products;


public enum ProductField
{
    Name,
    Description,
    Barcode,
    UnitType,
    TaxRate,
}


public enum ProductValidationCode
{
    Required,
    TooLong,
    Undefined,
    OutOfRange,
    TooPrecise,
}

public sealed record ProductValidationError(ProductField Field, ProductValidationCode Code, string Message);








public static class ProductValidator
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 1000;
    public const int BarcodeMaxLength = 50;


    public static readonly IReadOnlyList<string> UnitTypes = ["Unit", "Weight"];





    public static bool IsDefinedUnitType(string? unitType) =>
        !string.IsNullOrWhiteSpace(unitType)
        && UnitTypes.Contains(unitType.Trim(), StringComparer.OrdinalIgnoreCase);


    public static string NormalizeUnitType(string unitType) =>
        UnitTypes.First(u => string.Equals(u, unitType.Trim(), StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<ProductValidationError> Validate(
        string? name,
        string? description,
        string? barcode,
        string? unitType,
        decimal taxRate)
    {
        var errors = new List<ProductValidationError>();

        if (string.IsNullOrWhiteSpace(name))
        {
            errors.Add(new(ProductField.Name, ProductValidationCode.Required, "Ingresá el nombre del producto."));
        }
        else if (name.Length > NameMaxLength)
        {
            errors.Add(new(ProductField.Name, ProductValidationCode.TooLong, $"El nombre puede tener hasta {NameMaxLength} caracteres. Acortalo."));
        }

        if (description is { Length: > DescriptionMaxLength })
        {
            errors.Add(new(ProductField.Description, ProductValidationCode.TooLong, $"La descripción puede tener hasta {DescriptionMaxLength} caracteres. Acortala."));
        }

        if (barcode is { Length: > BarcodeMaxLength })
        {
            errors.Add(new(ProductField.Barcode, ProductValidationCode.TooLong, $"El código de barras puede tener hasta {BarcodeMaxLength} caracteres. Revisá que esté bien copiado."));
        }

        if (!IsDefinedUnitType(unitType))
        {
            errors.Add(new(ProductField.UnitType, ProductValidationCode.Undefined, "Elegí Unidad o Peso."));
        }

        if (!TaxRateSemantics.IsValidFraction(taxRate))
        {
            errors.Add(new(ProductField.TaxRate, ProductValidationCode.OutOfRange,
                $"Tax rate must be a fraction between {TaxRateSemantics.MinFraction} and {TaxRateSemantics.MaxFraction} (0.21 = 21%)."));
        }
        else if (!TaxRateSemantics.IsAtSupportedFractionPrecision(taxRate))
        {
            errors.Add(new(ProductField.TaxRate, ProductValidationCode.TooPrecise,
                $"Tax rate supports at most {TaxRateSemantics.MaxFractionDecimalDigits} decimal places (0.005 = 0.5%)."));
        }

        return errors;
    }
}
