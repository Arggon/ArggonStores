namespace ArggonStores.Shared.Products;










public static class TaxRateSemantics
{

    public const decimal MinFraction = 0m;


    public const decimal MaxFraction = 1m;


    public const decimal MinPercent = 0m;


    public const decimal MaxPercent = 100m;







    public const int MaxPercentDecimalDigits = 2;






    public const int MaxFractionDecimalDigits = MaxPercentDecimalDigits + 2;


    public static bool IsValidFraction(decimal fraction) => fraction is >= MinFraction and <= MaxFraction;


    public static bool IsValidPercent(decimal percent) => percent is >= MinPercent and <= MaxPercent;








    public static bool IsAtSupportedPercentPrecision(decimal percent)
        => decimal.Round(percent, MaxPercentDecimalDigits) == percent;








    public static bool IsAtSupportedFractionPrecision(decimal fraction)
        => decimal.Round(fraction, MaxFractionDecimalDigits) == fraction;


    public static decimal PercentFromFraction(decimal fraction) => fraction * 100m;


    public static decimal FractionFromPercent(decimal percent) => percent / 100m;
}
