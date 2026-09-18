namespace ArggonStores.Shared.Cart;

/// <summary>
/// Saturating decimal arithmetic for cart values hydrated from localStorage
/// (bug-issue-48 class, PR #172 follow-up). decimal operators throw
/// OverflowException instead of wrapping, so crafted extreme magnitudes must be
/// clamped to the decimal bounds before they can reach display sums and caps.
/// This is display-level convenience gating only — the server remains
/// authoritative for money and stock.
/// </summary>
public static class SaturatingMath
{
    /// <summary>
    /// <c>a + b</c> with saturation at <see cref="decimal.MaxValue"/> and
    /// <see cref="decimal.MinValue"/> (the same guard shape as the accumulation
    /// in <see cref="Sum"/>).
    /// </summary>
    public static decimal Add(decimal a, decimal b)
    {
        if (b > 0m && a > decimal.MaxValue - b)
        {
            return decimal.MaxValue; // saturate upward
        }

        if (b < 0m && a < decimal.MinValue - b)
        {
            return decimal.MinValue; // saturate downward
        }

        return a + b;
    }

    /// <summary>
    /// <c>a * b</c> with saturation at <see cref="decimal.MaxValue"/> and
    /// <see cref="decimal.MinValue"/>. A division-based pre-check cannot work
    /// here (dividing by <c>|b| &lt; 1</c> can itself overflow), so the
    /// operator's own OverflowException — reachable only with crafted
    /// pathological magnitudes — is converted into the bound by sign.
    /// </summary>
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

    /// <summary>
    /// Sum of per-line amounts with bidirectional saturation, floored at 0:
    /// negative per-line amounts from crafted localStorage data can never
    /// produce a negative total, and pathological magnitudes saturate instead
    /// of throwing OverflowException. The single clamp point shared by
    /// <see cref="CartQuantityMath"/> reserved-amount sums and the cart money
    /// totals.
    /// </summary>
    public static decimal Sum(IEnumerable<decimal> amounts)
    {
        decimal sum = 0m;
        foreach (var amount in amounts)
        {
            if (amount > 0m && sum > decimal.MaxValue - amount)
            {
                return decimal.MaxValue; // saturate; further positive lines cannot raise it
            }

            if (amount < 0m && sum < decimal.MinValue - amount)
            {
                sum = decimal.MinValue; // saturate downward; the final clamp floors at 0
                continue;
            }

            sum += amount;
        }

        return Math.Max(0m, sum);
    }
}
