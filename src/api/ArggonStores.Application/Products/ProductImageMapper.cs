using ArggonStores.Domain.Abstractions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Application.Products;

/// <summary>
/// Maps stored image references to the shared <see cref="ProductImageDto"/> shape used by
/// every product response: API-relative URL (the Blazor client resolves it against the API
/// origin), carousel order, and first-image-is-primary.
/// </summary>
public static class ProductImageMapper
{
    /// <summary>
    /// API-relative prefix that serves image bytes. Must stay in sync with the
    /// <c>api/product-images</c> route of the API's image controller.
    /// </summary>
    public const string UrlPrefix = "/api/product-images/";

    /// <summary>Maps one stored image reference to its response shape.</summary>
    public static ProductImageDto ToDto(ProductImageReference image) => new()
    {
        Id = image.Id,
        Url = UrlPrefix + image.Id,
        IsPrimary = image.SortOrder == 0,
        SortOrder = image.SortOrder,
    };

    /// <summary>Maps image references to response shapes in carousel order.</summary>
    public static IReadOnlyList<ProductImageDto> ToDtos(IEnumerable<ProductImageReference> images) =>
        images
            .OrderBy(image => image.SortOrder)
            .ThenBy(image => image.Id)
            .Select(ToDto)
            .ToList();

    /// <summary>
    /// Groups a batch of image references by product id. Every group is already in carousel
    /// order, so list read paths can look images up by product without ordering again.
    /// </summary>
    public static Dictionary<Guid, IReadOnlyList<ProductImageDto>> GroupByProduct(
        IEnumerable<ProductImageReference> images) =>
        images
            .GroupBy(image => image.ProductId)
            .ToDictionary(group => group.Key, ToDtos);

    /// <summary>Images of one product from a grouped batch, or an empty list when it has none.</summary>
    public static IReadOnlyList<ProductImageDto> ForProduct(
        Dictionary<Guid, IReadOnlyList<ProductImageDto>> imagesByProduct,
        Guid productId) =>
        imagesByProduct.TryGetValue(productId, out var images) ? images : [];
}
