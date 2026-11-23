using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;























public sealed class ArcaReceptorOptions
{
    public const string SectionName = "Billing:Receptor:Arca";

    public const string Homologacion = "Homologacion";
    public const string Production = "Production";

    public const string HomologacionLoginEndpoint = "https://wsaahomo.afip.gov.ar/ws/services/LoginCms";
    public const string HomologacionFeParamEndpoint = "https://wswhomo.afip.gov.ar/wsfev1/service.asmx";
    public const string ProductionLoginEndpoint = "https://wsaa.afip.gov.ar/ws/services/LoginCms";
    public const string ProductionFeParamEndpoint = "https://servicios1.afip.gov.ar/wsfev1/service.asmx";


    public bool Enabled { get; set; }


    public string Environment { get; set; } = Homologacion;


    public string ServiceName { get; set; } = "wsfe";


    public string? LoginEndpoint { get; set; }


    public string? FeParamEndpoint { get; set; }





    public string? Cuit { get; set; }






    public string? CertificatePath { get; set; }


    public string? PrivateKeyPath { get; set; }


    public string? CertificatePassword { get; set; }





    public string? CertificatePkcs12Base64 { get; set; }





    public int TicketRefreshMarginMinutes { get; set; } = 10;


    public int TicketMaxLifetimeMinutes { get; set; } = 720;





    public int CacheTtlSeconds { get; set; } = 3600;





    public int StaleRetentionSeconds { get; set; } = 604_800;


    public int HttpTimeoutSeconds { get; set; } = 20;





    public int FailureBackoffSeconds { get; set; } = 30;





    public string TicketSigningDigest { get; set; } = "SHA256";









    public List<ArcaConditionMapEntry> ConditionMap { get; set; } = [];


    public bool HasCertificateSource =>
        !string.IsNullOrWhiteSpace(CertificatePkcs12Base64) || !string.IsNullOrWhiteSpace(CertificatePath);





    public bool IsConfigured =>
        Enabled && NormalizeCuit(Cuit).Length == 11 && HasCertificateSource;

    public bool IsHomologacion =>
        string.Equals(Environment?.Trim(), Homologacion, StringComparison.OrdinalIgnoreCase);

    public string EffectiveLoginEndpoint =>
        string.IsNullOrWhiteSpace(LoginEndpoint)
            ? IsHomologacion ? HomologacionLoginEndpoint : ProductionLoginEndpoint
            : LoginEndpoint.Trim();

    public string EffectiveFeParamEndpoint =>
        string.IsNullOrWhiteSpace(FeParamEndpoint)
            ? IsHomologacion ? HomologacionFeParamEndpoint : ProductionFeParamEndpoint
            : FeParamEndpoint.Trim();


    public static string NormalizeCuit(string? cuit) =>
        cuit is null ? string.Empty : new string(cuit.Where(char.IsAsciiDigit).ToArray());

    internal static void ThrowIfInvalidEnvironment(string? environment)
    {
        if (!string.Equals(environment?.Trim(), Homologacion, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(environment?.Trim(), Production, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"{SectionName}:Environment must be '{Homologacion}' or '{Production}'.");
        }
    }
}





public sealed class ArcaConditionMapEntry
{
    public int ArcaId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string? Description { get; set; }
}
