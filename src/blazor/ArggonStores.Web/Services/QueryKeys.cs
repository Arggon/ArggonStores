namespace ArggonStores.Web.Services;

/// <summary>
/// Generates consistent, namespaced cache keys for query data.
/// Centralized query key generation pattern.
/// </summary>
public static class QueryKeys
{
    public static string Products(object? parameters = null, string? version = null)
    {
        var paramsPart = parameters != null ? SerializeParams(parameters) : null;
        if (!string.IsNullOrEmpty(version))
            return paramsPart != null ? $"products:{version}:{paramsPart}" : $"products:{version}";
        return paramsPart != null ? $"products:{paramsPart}" : "products";
    }

    public static string Product(Guid id, Guid? storeId = null, string? version = null)
    {
        var key = storeId.HasValue ? $"product:{id}:{storeId}" : $"product:{id}";
        return !string.IsNullOrEmpty(version) ? $"{key}:{version}" : key;
    }

    public static string ProductByBarcode(string barcode, Guid? storeId = null, string? version = null)
    {
        var escapedBarcode = Esc(barcode);
        var key = storeId.HasValue ? $"product:barcode:{escapedBarcode}:{storeId}" : $"product:barcode:{escapedBarcode}";
        return !string.IsNullOrEmpty(version) ? $"{key}:{version}" : key;
    }

    public static string TopSelling(Guid? storeId = null, string? version = null)
    {
        if (string.IsNullOrEmpty(version))
            return storeId.HasValue ? $"top-selling:{storeId}" : "top-selling";
        return storeId.HasValue ? $"top-selling:{version}:{storeId}" : $"top-selling:{version}";
    }

    public static string Catalog(int page = 1, int pageSize = 100, string? version = null)
    {
        var key = $"products:catalog:{page}:{pageSize}";
        return !string.IsNullOrEmpty(version) ? $"{key}:{version}" : key;
    }

    public static string Categories() => "categories";

    public static string Category(Guid id) => $"category:{id}";

    public static string Dashboard(Guid? storeId = null, string? version = null)
    {
        if (string.IsNullOrEmpty(version))
            return storeId.HasValue ? $"dashboard:stats:{storeId}" : "dashboard:stats";
        return storeId.HasValue ? $"dashboard:stats:{version}:{storeId}" : $"dashboard:stats:{version}";
    }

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

    public static string StoreBySubdomain(string subdomain) => $"store:subdomain:{Esc(subdomain)}";

    public static string StoreProducts(Guid storeId, string? version = null)
        => !string.IsNullOrEmpty(version) ? $"store:{storeId}:products:{version}" : $"store:{storeId}:products";

    public static string StoreInventory(Guid storeId, string? version = null)
        => !string.IsNullOrEmpty(version) ? $"store:{storeId}:inventory:{version}" : $"store:{storeId}:inventory";

    public static string StoreSettings(Guid storeId) => $"store:{storeId}:settings";

    public static string PublicStores() => "stores:public";

    public static string PublicStore(string subdomain) => $"store:public:{Esc(subdomain)}";

    public static string MarketplaceSearch(string query, int page = 1, int pageSize = 20)
        => $"marketplace:search:{Esc(query)}:page{page}:size{pageSize}";

    public static string StorefrontProducts(string? subdomain, string? search, int page, Guid? categoryId)
        => $"storefront:products:{Esc(subdomain)}:{Esc(search)}:{categoryId?.ToString() ?? ""}:p{page}";

    public static string StorefrontCategories(string? subdomain = null)
        => subdomain != null ? $"storefront:categories:{Esc(subdomain)}" : "storefront:categories";

    public static string StorefrontProduct(Guid id, string? subdomain = null)
        => subdomain != null ? $"storefront:product:{Esc(subdomain)}:{id}" : $"storefront:product:{id}";

    // Scoped by subdomain (task-storefront-getcartasync-sin-subdominio): carts are
    // store-scoped on the API, so a cached read for store A must never serve store B.
    // A null/empty subdomain keeps the legacy key shape ("cart:{id}").
    public static string Cart(Guid cartId, string? subdomain = null)
        => string.IsNullOrEmpty(subdomain) ? $"cart:{cartId}" : $"cart:{Esc(subdomain)}:{cartId}";

    public static string StorefrontOrder(Guid id) => $"storefront:order:{id}";

    /// <summary>
    /// Escapes a free-text segment (search terms, subdomains, barcodes) so it
    /// cannot contain the ':' separator and collide with the structured form
    /// of another cache key. Mirrors <see cref="SerializeParams"/>. Stable for
    /// inputs made of unreserved characters (letters, digits, '-', '_', '.', '~').
    /// </summary>
    private static string Esc(string? value)
        => Uri.EscapeDataString(value ?? "");

    private static string SerializeParams(object parameters)
    {
        var type = parameters.GetType();
        var parts = type.GetProperties()
            .Where(p => p.GetValue(parameters) != null)
            .Select(p => $"{p.Name}={Uri.EscapeDataString(p.GetValue(parameters)?.ToString() ?? "")}");
        return string.Join(":", parts);
    }
}
