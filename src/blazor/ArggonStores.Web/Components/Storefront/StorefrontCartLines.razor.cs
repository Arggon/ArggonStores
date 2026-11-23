using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Services;

namespace ArggonStores.Web.Components.Storefront;










public partial class StorefrontCartLines : ComponentBase
{

    [Parameter]
    public IReadOnlyList<Shared.Cart.CartItem> Lines { get; set; } = [];


    [Parameter]
    public IReadOnlyDictionary<Guid, CartLineError> LineErrors { get; set; } = new Dictionary<Guid, CartLineError>();


    [Parameter]
    public string? CurrencySymbol { get; set; }






    [Parameter]
    public Func<Shared.Cart.CartItem, string?>? CategoryLookup { get; set; }







    [Parameter]
    public bool TaxesEnabled { get; set; } = true;





    [Parameter]
    public EventCallback<(Guid ProductId, decimal Quantity)> OnQuantityChanged { get; set; }


    [Parameter]
    public EventCallback<Shared.Cart.CartItem> OnRemoveLine { get; set; }


    [Parameter]
    public EventCallback<Guid> OnAdjustLineError { get; set; }












    private static decimal GetCartLineMax(Shared.Cart.CartItem item) => Math.Max(item.Quantity, item.Stock);




    private static bool CanAdjustLineError(CartLineError error)
        => error.ServerQuantity is not null;

    private string? GetCartLineCategory(Shared.Cart.CartItem item) => CategoryLookup?.Invoke(item);





    private decimal GetLineDisplayAmount(Shared.Cart.CartItem item) =>
        TaxesEnabled
            ? item.UnitPrice * item.Quantity * (1 + item.TaxRate)
            : item.UnitPrice * item.Quantity;
}
