using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components.Storefront;













public partial class StorefrontMobileCartBar : ComponentBase, IDisposable
{
    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;


    [Parameter]
    public string? CurrencySymbol { get; set; }








    internal const string CartAsideElementId = "storefront-cart";



    private bool HasItems => CartState.Items.Count > 0;

    private string ItemsLabel =>
        CartState.Items.Count == 1 ? "1 artículo" : $"{CartState.Items.Count} artículos";

    protected override void OnInitialized()
    {



        CartState.OnChange += HandleCartStateChanged;
    }



    private void HandleCartStateChanged() => _ = InvokeAsync(StateHasChanged);






    private void HandleViewCart()
        => JSRuntime.InvokeVoidAsync("window.scrollReveal.toCartAside", CartAsideElementId);

    public void Dispose()
    {
        CartState.OnChange -= HandleCartStateChanged;
    }
}
