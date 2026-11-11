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

    /// <summary>
    /// Public base URL of the storefront web app (e.g. https://www.example.com), used to
    /// build Mercado Pago <c>back_urls</c> (#884). Always taken from configuration, never
    /// from the request Host header. Empty means no back_urls are sent (shopper stays on
    /// MP, as before). <c>auto_return</c> is only sent when this is an https URL, because
    /// MP rejects it otherwise (local http dev configs still get the back_urls).
    /// Env: PosSettings__StorefrontBaseUrl.
    /// </summary>
    public string? StorefrontBaseUrl { get; set; }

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
