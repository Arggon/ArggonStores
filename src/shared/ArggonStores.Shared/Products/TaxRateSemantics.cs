namespace ArggonStores.Shared.Products;

/// <summary>
/// Canonical tax-rate semantics shared by the API and the Blazor client: the
/// <c>TaxRate</c> field of every product request/response is a fraction of 1
/// (0.21 = 21%), while the POS product form collects the human-entered
/// percentage (0–100) and converts it on submit. Valid range for the stored
/// fraction is 0 ≤ rate ≤ 1 (owned by domain spec <c>domain-entities-049</c>);
/// the input/accepted-range behavior is owned by
/// <c>product-tax-rate-input-141</c>.
/// </summary>
public static class TaxRateSemantics
{
    /// <summary>Lowest valid stored tax-rate fraction (0%).</summary>
    public const decimal MinFraction = 0m;

    /// <summary>Highest valid stored tax-rate fraction (100%).</summary>
    public const decimal MaxFraction = 1m;

    /// <summary>Lowest valid percentage the POS input accepts (0%).</summary>
    public const decimal MinPercent = 0m;

    /// <summary>Highest valid percentage the POS input accepts (100%).</summary>
    public const decimal MaxPercent = 100m;

    /// <summary>True when <paramref name="fraction"/> is a valid stored tax rate (0 ≤ rate ≤ 1).</summary>
    public static bool IsValidFraction(decimal fraction) => fraction is >= MinFraction and <= MaxFraction;

    /// <summary>True when <paramref name="percent"/> is a valid POS percentage input (0 ≤ percent ≤ 100).</summary>
    public static bool IsValidPercent(decimal percent) => percent is >= MinPercent and <= MaxPercent;

    /// <summary>Converts a stored fraction (0.21) to its percentage value (21).</summary>
    public static decimal PercentFromFraction(decimal fraction) => fraction * 100m;

    /// <summary>Converts a percentage value (21) to the stored fraction (0.21).</summary>
    public static decimal FractionFromPercent(decimal percent) => percent / 100m;
}
