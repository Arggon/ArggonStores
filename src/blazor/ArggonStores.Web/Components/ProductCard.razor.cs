using Microsoft.AspNetCore.Components;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Components;

public partial class ProductCard
{
    [Parameter, EditorRequired]
    public StorefrontProductDto Product { get; set; } = default!;

    [Parameter]
    public EventCallback<StorefrontProductDto> OnAddToCart { get; set; }

    [Parameter]
    public string? CurrencySymbol { get; set; }

    [Parameter]
    public string? Href { get; set; }

    [Parameter]
    public bool TaxesEnabled { get; set; }

    [Parameter]
    public bool HighPriority { get; set; }

    private ProductImageDto? PrimaryImage
    {
        get
        {
            IReadOnlyList<ProductImageDto> images = Product.Images ?? [];
            return images.FirstOrDefault(image => image.IsPrimary) ?? images.FirstOrDefault();
        }
    }
}
