using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Shared.Billing;

namespace ArggonStores.Application.Billing.Receptor;

/// <summary>
/// Worker-side receptor resolution (design-974 §5.1 fail-closed): builds the Factura C receiver
/// from the <b>saved</b> receptor profile only, re-resolving the condition against the current
/// source at issue time. Returns null (→ <c>RECEIVER_CUIT_MISSING</c>, no ARCA call) when the
/// profile is missing or incomplete, or its key is no longer offered (AC-22). Never falls back to
/// the ticket fiscal data or to <c>Store.Name</c>.
/// </summary>
public static class ReceptorInvoiceReceiverResolver
{
    public static PlatformInvoiceReceiver? Resolve(
        ReceptorProfileSnapshot? profile,
        ReceptorConditionCatalogResult catalog,
        BillingReceptorOptions options)
    {
        if (profile is null || !catalog.Available)
            return null;
        var option = catalog.Find(profile.ConditionKey);
        if (option is null || option.CondicionIvaReceptorId <= 0)
            return null;
        if (!ReceptorDocRules.IsValidDocNro(option.DocTipo, profile.DocNro, options.Dni.MinDigits, options.Dni.MaxDigits))
            return null;
        if (!ReceptorDocRules.IsValidName(profile.Name))
            return null;

        return new PlatformInvoiceReceiver(
            DocTipo: option.DocTipo.ToString(System.Globalization.CultureInfo.InvariantCulture),
            DocNro: ReceptorDocRules.NormalizeDocNro(profile.DocNro),
            Name: profile.Name!.Trim(),
            IvaCondition: option.Key,
            CondicionIvaReceptorId: option.CondicionIvaReceptorId);
    }

    /// <summary>Server-side "complete" (SPEC §8.1): the same rules the worker applies.</summary>
    public static bool IsComplete(
        ReceptorProfileSnapshot? profile,
        ReceptorConditionCatalogResult catalog,
        BillingReceptorOptions options) =>
        Resolve(profile, catalog, options) is not null;
}
