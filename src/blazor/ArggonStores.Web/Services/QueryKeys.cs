namespace ArggonStores.Web.Services;

/// <summary>
/// Generates consistent, namespaced cache keys for query data.
/// Centralized query key generation pattern.
/// </summary>
public static class QueryKeys
{
    public static string Products(object? parameters = null)
        => parameters != null ? $"products:{SerializeParams(parameters)}" : "products";

    public static string Product(Guid id, Guid? storeId = null)
        => storeId.HasValue ? $"product:{id}:{storeId}" : $"product:{id}";

    public static string ProductByBarcode(string barcode, Guid? storeId = null)
        => storeId.HasValue ? $"product:barcode:{barcode}:{storeId}" : $"product:barcode:{barcode}";

    public static string TopSelling(Guid? storeId = null)
        => storeId.HasValue ? $"top-selling:{storeId}" : "top-selling";

    public static string Catalog() => "products:catalog";

    public static string Categories() => "categories";

    public static string Category(Guid id) => $"category:{id}";

    public static string Dashboard(Guid? storeId = null)
        => storeId.HasValue ? $"dashboard:stats:{storeId}" : "dashboard:stats";

    public static string Orders(object? parameters = null)
        => parameters != null ? $"orders:{SerializeParams(parameters)}" : "orders";

    public static string Order(Guid id) => $"order:{id}";

    public static string Sales(object? parameters = null)
        => parameters != null ? $"sales:{SerializeParams(parameters)}" : "sales";

    public static string Sale(Guid id, Guid? storeId = null)
        => storeId.HasValue ? $"sale:{id}:{storeId}" : $"sale:{id}";

    public static string SalesStats(Guid? storeId = null)
        => storeId.HasValue ? $"sales:stats:{storeId}" : "sales:stats";

    public static string Stores() => "stores";

    public static string Store(Guid id) => $"store:{id}";

    public static string StoreBySubdomain(string subdomain) => $"store:subdomain:{subdomain}";

    public static string StoreProducts(Guid storeId) => $"store:{storeId}:products";

    public static string StoreInventory(Guid storeId) => $"store:{storeId}:inventory";

    public static string PublicStores() => "stores:public";

    public static string PublicStore(string subdomain) => $"store:public:{subdomain}";

    public static string MarketplaceSearch(string query) => $"marketplace:search:{query}";

    public static string StorefrontProducts(object? parameters = null)
        => parameters != null ? $"storefront:products:{SerializeParams(parameters)}" : "storefront:products";

    public static string StorefrontProduct(Guid id) => $"storefront:product:{id}";

    public static string Cart(Guid cartId) => $"cart:{cartId}";

    public static string StorefrontOrder(Guid id) => $"storefront:order:{id}";

    private static string SerializeParams(object parameters)
    {
        var type = parameters.GetType();
        var parts = type.GetProperties()
            .Where(p => p.GetValue(parameters) != null)
            .Select(p => $"{p.Name}={Uri.EscapeDataString(p.GetValue(parameters)?.ToString() ?? "")}");
        return string.Join(":", parts);
    }
}
