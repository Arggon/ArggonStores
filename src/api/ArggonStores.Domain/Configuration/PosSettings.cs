namespace ArggonStores.Domain.Configuration;

public class PosSettings
{
    /// <summary>Single source of truth for the default currency symbol.</summary>
    public const string DefaultCurrencySymbol = "$";

    /// <summary>
    /// Default ISO 4217 currency for MercadoPago preferences, card payments and the
    /// webhook currency check. ARS because ArggonStores is an Argentine product;
    /// override with PosSettings:CurrencyCode (env PosSettings__CurrencyCode).
    /// </summary>
    public const string DefaultCurrencyCode = "ARS";

    public string StoreName { get; set; } = string.Empty;
    public string StoreAddress { get; set; } = string.Empty;
    public string CurrencySymbol { get; set; } = DefaultCurrencySymbol;
    public string CurrencyCode { get; set; } = DefaultCurrencyCode;
    public decimal DefaultTaxRate { get; set; } = 0.08m;
    public string TerminalId { get; set; } = "T001";
    public string ApiBaseUrl { get; set; } = "http://localhost:5000";

    [Obsolete("Global MercadoPago credentials are deprecated in favor of per-store credentials resolved via IStoreMercadoPagoResolver. Kept only for rollback.")]
    public MercadoPagoSettings MercadoPago { get; set; } = new();

    public class MercadoPagoSettings
    {
        public bool Enabled { get; set; } = true;
        public string AccessToken { get; set; } = string.Empty;
        public string PublicKey { get; set; } = string.Empty;
        public string WebhookSecret { get; set; } = string.Empty;
        public string Mode { get; set; } = "sandbox";

        /// <summary>
        /// Rollback switch (design D6, Migration Plan step 6): when <see langword="true"/>,
        /// payment/webhook runtime falls back to these global credentials for stores that
        /// have no per-store credentials yet. Defaults to <see langword="false"/> so the
        /// per-store path is the only one; set it only while per-store rollout is incomplete.
        /// </summary>
        public bool FallbackEnabled { get; set; }
    }
}
