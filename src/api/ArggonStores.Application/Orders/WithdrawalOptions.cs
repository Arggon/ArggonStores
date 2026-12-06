namespace ArggonStores.Application.Orders;

public sealed class WithdrawalOptions
{
    public const string SectionName = "Storefront";

    public bool WithdrawalRequestsEnabled { get; set; } = true;

    public int WithdrawalWindowDays { get; set; } = 10;

    public int MerchantResponseHours { get; set; } = 72;
}
