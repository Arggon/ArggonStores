using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;











internal static class ProductImagesResolver
{

    public static ProductImageDto ResolveImage(this IApiClient apiClient, ProductImageDto image) =>
        string.IsNullOrEmpty(image.Url) ? image : image with { Url = apiClient.ResolveApiUrl(image.Url) };


    public static IReadOnlyList<ProductImageDto> ResolveImages(this IApiClient apiClient, IReadOnlyList<ProductImageDto>? images)
    {
        if (images is null || images.Count == 0)
        {
            return [];
        }

        return images.Select(apiClient.ResolveImage).ToList();
    }


    public static ProductDto WithResolvedImages(this IApiClient apiClient, ProductDto product) =>
        product.Images.Count == 0
            ? product
            : product with { Images = apiClient.ResolveImages(product.Images) };


    public static ProductDetailDto WithResolvedImages(this IApiClient apiClient, ProductDetailDto product) =>
        product.Images.Count == 0
            ? product
            : product with { Images = apiClient.ResolveImages(product.Images) };


    public static StorefrontProductDto WithResolvedImages(this IApiClient apiClient, StorefrontProductDto product) =>
        product.Images.Count == 0
            ? product
            : product with { Images = apiClient.ResolveImages(product.Images) };


    public static PaginatedResponse<ProductDto> WithResolvedImages(this IApiClient apiClient, PaginatedResponse<ProductDto> page) =>
        page.Items.Count == 0
            ? page
            : page with { Items = page.Items.Select(apiClient.WithResolvedImages).ToList() };


    public static PaginatedResponse<StorefrontProductDto> WithResolvedImages(this IApiClient apiClient, PaginatedResponse<StorefrontProductDto> page) =>
        page.Items.Count == 0
            ? page
            : page with { Items = page.Items.Select(apiClient.WithResolvedImages).ToList() };
}
