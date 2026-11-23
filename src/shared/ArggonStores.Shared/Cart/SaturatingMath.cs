namespace ArggonStores.Shared.Cart;









public static class SaturatingMath
{





    public static decimal Add(decimal a, decimal b)
    {
        if (b > 0m && a > decimal.MaxValue - b)
        {
            return decimal.MaxValue;
        }

        if (b < 0m && a < decimal.MinValue - b)
        {
            return decimal.MinValue;
        }

        return a + b;
    }








    public static decimal Multiply(decimal a, decimal b)
    {
        try
        {
            return a * b;
        }
        catch (OverflowException)
        {
            return (a > 0m) == (b > 0m) ? decimal.MaxValue : decimal.MinValue;
        }
    }









    public static decimal Sum(IEnumerable<decimal> amounts)
    {
        decimal sum = 0m;
        foreach (var amount in amounts)
        {
            if (amount > 0m && sum > decimal.MaxValue - amount)
            {
                return decimal.MaxValue;
            }

            if (amount < 0m && sum < decimal.MinValue - amount)
            {
                sum = decimal.MinValue;
                continue;
            }

            sum += amount;
        }

        return Math.Max(0m, sum);
    }
}
