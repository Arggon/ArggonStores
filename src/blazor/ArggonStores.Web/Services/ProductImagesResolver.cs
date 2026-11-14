using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Resolves the API-relative image URLs carried by product DTOs against the API
/// origin (ADR-0014): the API returns <c>/api/product-images/{id}</c> and the WASM
/// host and the API are different origins in every deployment. Resolution lives in
/// the service layer — the components never inject <see cref="IApiClient"/> — at
/// fetch time, so cached query results already carry absolute URLs.
/// Images without a URL and DTOs without images are returned untouched, which keeps
/// test doubles (whose <see cref="IApiClient.ResolveApiUrl"/> returns the path
/// unchanged) and image-less products on the zero-copy path.
/// </summary>
internal static class ProductImagesResolver
{
    /// <summary>Resolves one image's <see cref="ProductImageDto.Url"/> to an absolute URL.</summary>
    public static ProductImageDto ResolveImage(this IApiClient apiClient, ProductImageDto image) =>
        string.IsNullOrEmpty(image.Url) ? image : image with { Url = apiClient.ResolveApiUrl(image.Url) };

    /// <summary>Resolves every image URL in the ordered set; null/empty maps to an empty list.</summary>
    public static IReadOnlyList<ProductImageDto> ResolveImages(this IApiClient apiClient, IReadOnlyList<ProductImageDto>? images)
    {
        if (images is null || images.Count == 0)
        {
            return [];
        }

        return images.Select(apiClient.ResolveImage).ToList();
    }

    /// <summary>Returns <paramref name="product"/> with its image URLs resolved.</summary>
    public static ProductDto WithResolvedImages(this IApiClient apiClient, ProductDto product) =>
        product.Images.Count == 0
            ? product
            : product with { Images = apiClient.ResolveImages(product.Images) };

    /// <summary>Returns <paramref name="product"/> with its image URLs resolved.</summary>
    public static ProductDetailDto WithResolvedImages(this IApiClient apiClient, ProductDetailDto product) =>
        product.Images.Count == 0
            ? product
            : product with { Images = apiClient.ResolveImages(product.Images) };

    /// <summary>Returns <paramref name="product"/> with its image URLs resolved.</summary>
    public static StorefrontProductDto WithResolvedImages(this IApiClient apiClient, StorefrontProductDto product) =>
        product.Images.Count == 0
            ? product
            : product with { Images = apiClient.ResolveImages(product.Images) };

    /// <summary>Returns <paramref name="page"/> with every product's image URLs resolved.</summary>
    public static PaginatedResponse<ProductDto> WithResolvedImages(this IApiClient apiClient, PaginatedResponse<ProductDto> page) =>
        page.Items.Count == 0
            ? page
            : page with { Items = page.Items.Select(apiClient.WithResolvedImages).ToList() };

    /// <summary>Returns <paramref name="page"/> with every product's image URLs resolved.</summary>
    public static PaginatedResponse<StorefrontProductDto> WithResolvedImages(this IApiClient apiClient, PaginatedResponse<StorefrontProductDto> page) =>
        page.Items.Count == 0
            ? page
            : page with { Items = page.Items.Select(apiClient.WithResolvedImages).ToList() };
}
