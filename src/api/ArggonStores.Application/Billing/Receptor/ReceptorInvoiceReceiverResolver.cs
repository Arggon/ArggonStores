using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Shared.Billing;

namespace ArggonStores.Application.Billing.Receptor;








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


    public static bool IsComplete(
        ReceptorProfileSnapshot? profile,
        ReceptorConditionCatalogResult catalog,
        BillingReceptorOptions options) =>
        Resolve(profile, catalog, options) is not null;
}
