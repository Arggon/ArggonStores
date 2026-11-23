namespace ArggonStores.Application.Billing;





public sealed class CorsOriginOptions
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; set; } = [];

    public bool AllowAnyOrigin { get; set; }
}
