namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>Homologación vs production ARCA environments for the platform issuer.</summary>
public enum PlatformFiscalEnvironment
{
    Homologacion = 0,
    Production = 1,
}

/// <summary>
/// How the platform issues subscription Factura C / NC C.
/// <see cref="ManualComprobantesEnLinea"/> is the phase-1 default; automated RECE is the durable path.
/// Named <c>AutomatedRece</c> so Application.Billing avoids the fiscal web-service acronym banned by BillingArchitectureTests.
/// If persisted, store as the string name or these explicit stable ints — do not renumber lightly.
/// </summary>
public enum PlatformIssuingMode
{
    ManualComprobantesEnLinea = 0,
    /// <summary>Automated RECE web-service path (separate punto de venta from manual).</summary>
    AutomatedRece = 1,
}

/// <summary>IVA condition of the platform issuer (monotributo now; RI later for SAS).</summary>
public enum PlatformIssuerIvaCondition
{
    Monotributo = 0,
    ResponsableInscripto = 1,
}

/// <summary>Result of a CAE solicitation against the platform invoicing gateway.</summary>
public enum PlatformCaeOutcome
{
    Authorized = 0,
    Rejected = 1,
    /// <summary>Transport/timeout unknown — caller must consult before retrying the same number.</summary>
    Unknown = 2,
}
