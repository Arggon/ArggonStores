namespace ArggonStores.Infrastructure.Billing;










public sealed class PlatformMercadoPagoOptions
{
    public const string SectionName = "PlatformMercadoPago";


    public string AccessToken { get; set; } = "";





    public string WebhookSecret { get; set; } = "";





    public bool UseSandbox { get; set; } = true;





    public bool AllowLiveArrepentimientoRefunds { get; set; }
}
