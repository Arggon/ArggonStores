using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;

/// <summary>
/// <c>Billing:Receptor:Arca</c> — the live <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c>
/// adapter switch (task-1266-condition-seed-or-feparam, Q1 option (b), 2026-11-12).
/// <para>
/// <b>Inert by default.</b> <see cref="Enabled"/> is <c>false</c>, so the API keeps
/// <c>ConfigSeedReceptorConditionSource</c> (empty seed → fail-closed, unchanged). The adapter is
/// registered only when the switch is on <b>and</b> the instance is configured
/// (<see cref="IsConfigured"/>). No default in this class enables anything.
/// </para>
/// <para>
/// <b>Secrets:</b> <see cref="Cuit"/>, <see cref="CertificatePassword"/> and
/// <see cref="CertificatePkcs12Base64"/> come from Azure Key Vault references or mounted files.
/// They are never committed, never logged and never echoed back. <see cref="CertificatePath"/> /
/// <see cref="PrivateKeyPath"/> are paths only (the secret file content is mounted, not committed).
/// </para>
/// <para>
/// Homologación is the default <see cref="Environment"/>; a production endpoint is configurable
/// but must stay unused while the billing flags are off (the Lead/Gonzalo authorize any live smoke
/// separately). Phase 2 of design-771 replaces this local certificate/TRA signing with the
/// Key Vault <c>arca-platform</c> HSM key; this slice is the minimal seam implementation only.
/// </para>
/// </summary>
public sealed class ArcaReceptorOptions
{
    public const string SectionName = "Billing:Receptor:Arca";

    public const string Homologacion = "Homologacion";
    public const string Production = "Production";

    public const string HomologacionLoginEndpoint = "https://wsaahomo.afip.gov.ar/ws/services/LoginCms";
    public const string HomologacionFeParamEndpoint = "https://wswhomo.afip.gov.ar/wsfev1/service.asmx";
    public const string ProductionLoginEndpoint = "https://wsaa.afip.gov.ar/ws/services/LoginCms";
    public const string ProductionFeParamEndpoint = "https://servicios1.afip.gov.ar/wsfev1/service.asmx";

    /// <summary>Master switch. Default <c>false</c> — the live adapter never registers by default.</summary>
    public bool Enabled { get; set; }

    /// <summary><see cref="Homologacion"/> (default) or <see cref="Production"/>; validated strictly.</summary>
    public string Environment { get; set; } = Homologacion;

    /// <summary>WSAA service name the access ticket is requested for. Default <c>wsfe</c>.</summary>
    public string ServiceName { get; set; } = "wsfe";

    /// <summary>Optional explicit WSAA login endpoint; empty → derived from <see cref="Environment"/>.</summary>
    public string? LoginEndpoint { get; set; }

    /// <summary>Optional explicit WSFEv1 endpoint; empty → derived from <see cref="Environment"/>.</summary>
    public string? FeParamEndpoint { get; set; }

    /// <summary>
    /// Represented platform CUIT (11 digits). Treat as sensitive configuration: never logged,
    /// never returned by an endpoint. Read from a Key Vault reference in deployed environments.
    /// </summary>
    public string? Cuit { get; set; }

    /// <summary>
    /// PKCS#12 (<c>.p12</c>/<c>.pfx</c>) certificate path, or a PEM certificate path when
    /// <see cref="PrivateKeyPath"/> points at the matching PEM private key. The file is mounted
    /// from a secret; its content is never committed.
    /// </summary>
    public string? CertificatePath { get; set; }

    /// <summary>PEM private key path; only used when <see cref="CertificatePath"/> is PEM.</summary>
    public string? PrivateKeyPath { get; set; }

    /// <summary>PKCS#12 password (Key Vault secret reference). Never logged.</summary>
    public string? CertificatePassword { get; set; }

    /// <summary>
    /// Base64 PKCS#12 supplied directly (Azure Key Vault secret reference / env var). Takes
    /// precedence over <see cref="CertificatePath"/>.
    /// </summary>
    public string? CertificatePkcs12Base64 { get; set; }

    /// <summary>
    /// Refresh the access ticket this long before it expires. Design-771 §3/D1: at least 10
    /// minutes; the ticket itself is capped by <see cref="TicketMaxLifetimeMinutes"/>.
    /// </summary>
    public int TicketRefreshMarginMinutes { get; set; } = 10;

    /// <summary>Hard cap on how long a cached access ticket may be reused. Design-771 default 12 h.</summary>
    public int TicketMaxLifetimeMinutes { get; set; } = 720;

    /// <summary>
    /// How long a successful <c>FEParamGetCondicionIvaReceptor</c> answer stays fresh (no new
    /// ARCA call). Default 1 h. Must be positive.
    /// </summary>
    public int CacheTtlSeconds { get; set; } = 3600;

    /// <summary>
    /// Maximum age of the last good answer that may still be served with
    /// <c>Source="cache"</c> after a failed call. Default 7 days; <c>0</c> disables stale serving.
    /// </summary>
    public int StaleRetentionSeconds { get; set; } = 604_800;

    /// <summary>HTTP timeout for WSAA/FEParam calls. Default 20 s.</summary>
    public int HttpTimeoutSeconds { get; set; } = 20;

    /// <summary>
    /// Minimum wait between failed refresh attempts so an ARCA outage is not hammered by every
    /// store request. Default 30 s; <c>0</c> retries on the next request.
    /// </summary>
    public int FailureBackoffSeconds { get; set; } = 30;

    /// <summary>
    /// CMS digest for the TRA signature: <c>SHA256</c> (default) or the <c>SHA1</c> compatibility
    /// fallback. Homologación smoke confirms which one ARCA accepts for the issued certificate.
    /// </summary>
    public string TicketSigningDigest { get; set; } = "SHA256";

    /// <summary>
    /// Optional mapping override (data-driven table) from the official ARCA
    /// <c>CondicionIVAReceptorId</c> to an internal
    /// <see cref="ArggonStores.Shared.Billing.ReceptorDocRules"/> key. When non-empty it
    /// <b>replaces</b> <see cref="ArcaConditionMapping.DefaultRules"/> entirely, so the contador
    /// can correct the residual Q1 mapping without a code change. Keys and duplicate IDs are
    /// validated at startup.
    /// </summary>
    public List<ArcaConditionMapEntry> ConditionMap { get; set; } = [];

    /// <summary>True when a certificate source (inline PKCS#12 or a path) is present.</summary>
    public bool HasCertificateSource =>
        !string.IsNullOrWhiteSpace(CertificatePkcs12Base64) || !string.IsNullOrWhiteSpace(CertificatePath);

    /// <summary>
    /// The adapter is active only when explicitly enabled <b>and</b> the CUIT/certificate are
    /// present. Otherwise the seed source stays registered (fail-closed, startup warns).
    /// </summary>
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

    /// <summary>Keeps only ASCII digits (the CUIT may be copied with dashes).</summary>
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

/// <summary>
/// One row of the contador-overridable official ARCA <c>CondicionIVAReceptorId</c> → internal key
/// mapping. <see cref="Description"/> is documentation only.
/// </summary>
public sealed class ArcaConditionMapEntry
{
    public int ArcaId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string? Description { get; set; }
}
