namespace ArggonStores.Web.Services.Abstractions;

public interface IFeatureFlags
{
    bool IsMarketplaceEnabled { get; }

    /// <summary>
    /// Whether IVA is computed for new sales/carts/orders (task-flag-disable-taxes).
    /// When false the cart states report 0 tax and the tax UI (IVA rows, labels and
    /// the product tax-rate field) hides; the API applies the same flag server-side
    /// via <c>Features:Taxes:Enabled</c>.
    /// </summary>
    bool AreTaxesEnabled { get; }
}
