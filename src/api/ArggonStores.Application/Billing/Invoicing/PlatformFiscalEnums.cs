namespace ArggonStores.Application.Billing.Invoicing;


public enum PlatformFiscalEnvironment
{
    Homologacion = 0,
    Production = 1,
}







public enum PlatformIssuingMode
{
    ManualComprobantesEnLinea = 0,

    AutomatedRece = 1,
}


public enum PlatformIssuerIvaCondition
{
    Monotributo = 0,
    ResponsableInscripto = 1,
}


public enum PlatformCaeOutcome
{
    Authorized = 0,
    Rejected = 1,

    Unknown = 2,
}
