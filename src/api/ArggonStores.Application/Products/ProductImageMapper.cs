using ArggonStores.Domain.Abstractions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Application.Products;






public static class ProductImageMapper
{




    public const string UrlPrefix = "/api/product-images/";


    public static ProductImageDto ToDto(ProductImageReference image) => new()
    {
        Id = image.Id,
        Url = UrlPrefix + image.Id,
        IsPrimary = image.SortOrder == 0,
        SortOrder = image.SortOrder,
    };


    public static IReadOnlyList<ProductImageDto> ToDtos(IEnumerable<ProductImageReference> images) =>
        images
            .OrderBy(image => image.SortOrder)
            .ThenBy(image => image.Id)
            .Select(ToDto)
            .ToList();





    public static Dictionary<Guid, IReadOnlyList<ProductImageDto>> GroupByProduct(
        IEnumerable<ProductImageReference> images) =>
        images
            .GroupBy(image => image.ProductId)
            .ToDictionary(group => group.Key, ToDtos);


    public static IReadOnlyList<ProductImageDto> ForProduct(
        Dictionary<Guid, IReadOnlyList<ProductImageDto>> imagesByProduct,
        Guid productId) =>
        imagesByProduct.TryGetValue(productId, out var images) ? images : [];
}
