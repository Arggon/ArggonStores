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
}
