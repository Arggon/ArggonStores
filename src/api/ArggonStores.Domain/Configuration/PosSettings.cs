namespace ArggonStores.Domain.Configuration;

public class PosSettings
{
    public string StoreName { get; set; } = string.Empty;
    public string StoreAddress { get; set; } = string.Empty;
    public string CurrencySymbol { get; set; } = "$";
    public string CurrencyCode { get; set; } = "USD";
    public decimal DefaultTaxRate { get; set; } = 0.08m;
    public string TerminalId { get; set; } = "T001";
}
