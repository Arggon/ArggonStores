namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Factura C / NC C money mapping for monotributo SaaS fees (design-974 §5.1 / Finance).
/// ImpNeto = ImpTotal; ImpIVA = 0; no AlicIva; ImpTrib = 0. Contador confirms before prod.
/// </summary>
public static class PlatformFacturaCMoney
{
    public const string ArsCurrencyCode = "ARS";
    public const string PesMonId = "PES";
    public const decimal PesCotizacion = 1m;

    /// <summary>Concepto = 2 (servicios) for subscription billing cycles.</summary>
    public const int ConceptoServicios = 2;

    /// <summary>Typical Factura C code (confirm via tipos-comprobante catalog at onboarding).</summary>
    public const int FacturaCCbteTipo = 11;

    /// <summary>Typical Nota de crédito C code.</summary>
    public const int NotaCreditoCCbteTipo = 13;

    /// <summary>DocTipo 80 = CUIT for identified receptor.</summary>
    public const int ReceiverDocTipoCuit = 80;

    public static void EnsureArsAmount(decimal amountArs, string paramName = "amountArs")
    {
        // Factura C / NC C ImpTotal comes from a paid subscription fee — design-974 does not allow $0.
        if (amountArs <= 0m)
            throw new ArgumentOutOfRangeException(paramName, amountArs, "ARS amount must be greater than zero.");
        // decimal(18,2) — reject more than 2 fractional digits.
        if (decimal.Round(amountArs, 2, MidpointRounding.AwayFromZero) != amountArs)
            throw new ArgumentOutOfRangeException(paramName, amountArs, "ARS amount must have at most 2 decimal places.");
    }

    public static (decimal ImpTotal, decimal ImpNeto, decimal ImpIva, decimal ImpTrib) MapFacturaC(decimal amountArs)
    {
        EnsureArsAmount(amountArs);
        return (amountArs, amountArs, 0m, 0m);
    }
}
