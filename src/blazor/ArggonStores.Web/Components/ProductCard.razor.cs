using Microsoft.AspNetCore.Components;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Components;

// Partial class generated from ProductCard.razor
public partial class ProductCard
{
    /// <summary>Product rendered by the card.</summary>
    [Parameter, EditorRequired]
    public StorefrontProductDto Product { get; set; } = default!;

    /// <summary>Invoked when the user taps "Agregar"; cart concerns stay with the parent.</summary>
    [Parameter]
    public EventCallback<StorefrontProductDto> OnAddToCart { get; set; }

    /// <summary>Store-configured currency symbol (design D4); null falls back to "$".</summary>
    [Parameter]
    public string? CurrencySymbol { get; set; }

    /// <summary>
    /// Optional detail-page URL the whole card links to (task-issue-20, opción B of
    /// #297): the storefront grid passes <c>/product/{id}?store={subdomain}</c> so the
    /// card gets real anchor semantics (middle-click, open-in-new-tab). Null/empty
    /// renders the card bare with no link wrapper.
    /// </summary>
    [Parameter]
    public string? Href { get; set; }

    // Storefront shows final prices incl. IVA (bug-storefront-prices-exclude-iva);
    // the host passes the tax kill-switch state (IStorefrontCartState.AreTaxesEnabled).
    [Parameter]
    public bool TaxesEnabled { get; set; }

    /// <summary>
    /// Image the card renders (spec-product-images-147): the first image of the
    /// ordered set — the API flags it primary — tolerating a set whose primary flag
    /// is out of order. Null renders the existing emoji placeholder.
    /// </summary>
    private ProductImageDto? PrimaryImage
    {
        get
        {
            IReadOnlyList<ProductImageDto> images = Product.Images ?? [];
            return images.FirstOrDefault(image => image.IsPrimary) ?? images.FirstOrDefault();
        }
    }
}
