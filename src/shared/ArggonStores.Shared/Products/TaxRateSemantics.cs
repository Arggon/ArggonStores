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

    /// <summary>
    /// Most fraction digits the POS tax-percentage input accepts (a 0.01% step,
    /// the granularity its number input's <c>step</c> advertises). The stored
    /// fraction carries two more places (<see cref="MaxFractionDecimalDigits"/>),
    /// because percent → fraction shifts the point two positions.
    /// </summary>
    public const int MaxPercentDecimalDigits = 2;

    /// <summary>
    /// Most decimal places the stored tax-rate fraction supports (0.005 = 0.5%).
    /// The persistence schema (decimal(18,4)) and the API validation both pin
    /// this scale, so any accepted value survives storage without rounding.
    /// </summary>
    public const int MaxFractionDecimalDigits = MaxPercentDecimalDigits + 2;

    /// <summary>True when <paramref name="fraction"/> is a valid stored tax rate (0 ≤ rate ≤ 1).</summary>
    public static bool IsValidFraction(decimal fraction) => fraction is >= MinFraction and <= MaxFraction;

    /// <summary>True when <paramref name="percent"/> is a valid POS percentage input (0 ≤ percent ≤ 100).</summary>
    public static bool IsValidPercent(decimal percent) => percent is >= MinPercent and <= MaxPercent;

    /// <summary>
    /// True when <paramref name="percent"/> carries at most
    /// <see cref="MaxPercentDecimalDigits"/> fraction digits — i.e. the value the
    /// manager typed survives the percent→fraction conversion and the stored
    /// scale exactly. Finer entries are rejected visibly, never rounded
    /// (bug-tax-rate-column-precision-silently-rounds-sub-percent-inputs).
    /// </summary>
    public static bool IsAtSupportedPercentPrecision(decimal percent)
        => decimal.Round(percent, MaxPercentDecimalDigits) == percent;

    /// <summary>
    /// True when <paramref name="fraction"/> carries at most
    /// <see cref="MaxFractionDecimalDigits"/> decimal places — the client-agnostic
    /// persistence backstop mirroring <see cref="IsAtSupportedPercentPrecision"/>
    /// on the wire representation. Finer values would be rounded by the column
    /// scale, so the API rejects them with a validation error instead.
    /// </summary>
    public static bool IsAtSupportedFractionPrecision(decimal fraction)
        => decimal.Round(fraction, MaxFractionDecimalDigits) == fraction;

    /// <summary>Converts a stored fraction (0.21) to its percentage value (21).</summary>
    public static decimal PercentFromFraction(decimal fraction) => fraction * 100m;

    /// <summary>Converts a percentage value (21) to the stored fraction (0.21).</summary>
    public static decimal FractionFromPercent(decimal percent) => percent / 100m;
}
