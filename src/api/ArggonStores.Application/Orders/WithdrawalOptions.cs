namespace ArggonStores.Application.Orders;

/// <summary>
/// Buyer withdrawal (arrepentimiento) MVP flags (#749). Config key:
/// <c>Storefront:WithdrawalRequestsEnabled</c> (default false — no public surface).
/// </summary>
public sealed class WithdrawalOptions
{
    public const string SectionName = "Storefront";

    public bool WithdrawalRequestsEnabled { get; set; }

    /// <summary>Days the buyer has to request the withdrawal (Ley 24.240 art. 34).</summary>
    public int WithdrawalWindowDays { get; set; } = 10;

    /// <summary>Operational window for the Merchant to respond/react.</summary>
    public int MerchantResponseHours { get; set; } = 72;
}
