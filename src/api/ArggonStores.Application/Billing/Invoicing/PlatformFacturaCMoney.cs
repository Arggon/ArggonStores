namespace ArggonStores.Application.Billing.Invoicing;





public static class PlatformFacturaCMoney
{
    public const string ArsCurrencyCode = "ARS";
    public const string PesMonId = "PES";
    public const decimal PesCotizacion = 1m;


    public const int ConceptoServicios = 2;


    public const int FacturaCCbteTipo = 11;


    public const int NotaCreditoCCbteTipo = 13;


    public const int ReceiverDocTipoCuit = 80;

    public static void EnsureArsAmount(decimal amountArs, string paramName = "amountArs")
    {

        if (amountArs <= 0m)
            throw new ArgumentOutOfRangeException(paramName, amountArs, "ARS amount must be greater than zero.");

        if (decimal.Round(amountArs, 2, MidpointRounding.AwayFromZero) != amountArs)
            throw new ArgumentOutOfRangeException(paramName, amountArs, "ARS amount must have at most 2 decimal places.");
    }

    public static (decimal ImpTotal, decimal ImpNeto, decimal ImpIva, decimal ImpTrib) MapFacturaC(decimal amountArs)
    {
        EnsureArsAmount(amountArs);
        return (amountArs, amountArs, 0m, 0m);
    }
}
