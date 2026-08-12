namespace ArggonStores.Domain.Configuration;

public class PosSettings
{
    public string StoreName { get; set; } = string.Empty;
    public string StoreAddress { get; set; } = string.Empty;
    public string CurrencySymbol { get; set; } = "$";
    public string CurrencyCode { get; set; } = "USD";
    public decimal DefaultTaxRate { get; set; } = 0.08m;
    public string TerminalId { get; set; } = "T001";
    public string ApiBaseUrl { get; set; } = "http://localhost:5000";
    public MercadoPagoSettings MercadoPago { get; set; } = new();

    public class MercadoPagoSettings
    {
        public bool Enabled { get; set; } = true;
        public string AccessToken { get; set; } = string.Empty;
        public string PublicKey { get; set; } = string.Empty;
        public string WebhookSecret { get; set; } = string.Empty;
        public string Mode { get; set; } = "sandbox";
    }
}
