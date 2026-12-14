namespace ArggonStores.Shared.Formatting;

public static class MoneyMath
{
    public static decimal Round(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
