using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Components.Inventory;

public partial class InventoryPriceModal : ComponentBase
{
    [Inject] private IStorePricingClientService StoreService { get; set; } = default!;
    [Inject] private IAuthState AuthState { get; set; } = default!;
    [Inject] private ILogger<InventoryPriceModal> Logger { get; set; } = default!;
    [Inject] private IJSRuntime JsRuntime { get; set; } = default!;

    [Parameter] public bool IsOpen { get; set; }
    [Parameter] public ProductDto? Product { get; set; }
    [Parameter] public EventCallback OnClose { get; set; }
    [Parameter] public EventCallback<decimal> OnPriceSaved { get; set; }

    private string priceInput = "";
    private string? priceError;
    private bool isSavingPrice = false;
    private ElementReference priceModalInputRef;
    private readonly PendingFocus focusPriceInput = new();

    // Names the dialog: the product-name heading is the title of this surface
    // (same convention as StorefrontWeightModal's titleId).
    private readonly string titleId = $"inventory-price-title-{Guid.NewGuid():N}";

    protected override void OnParametersSet()
    {
        if (IsOpen && Product != null)
        {
            // Canonical DOM text: a boxed decimal binding would render "15,5" under a
            // comma-decimal locale, which the browser sanitizes to an empty value.
            priceInput = Formatting.FormatNumberInput(Product.Price);
            priceError = null;
            focusPriceInput.Request();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await focusPriceInput.RunAsync(() => JsRuntime.FocusAndSelectAsync(priceModalInputRef));
    }

    private void HandlePriceInput(ChangeEventArgs e)
    {
        priceInput = e.Value?.ToString() ?? "";
        priceError = null;
    }

    private async Task HandlePriceModalKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Enter")
        {
            await SavePriceFromModal();
        }
        else if (e.Key == "Escape")
        {
            await HandleClose();
        }
    }

    private async Task SavePriceFromModal()
    {
        if (Product == null) return;

        if (!Formatting.TryParseNumberInput(priceInput, out var price))
        {
            priceError = "Ingresá un precio válido (usá el punto decimal, ej. 10.5)";
            return;
        }

        if (price < 0)
        {
            priceError = "El precio no puede ser negativo";
            return;
        }

        isSavingPrice = true;
        try
        {
            var currentPrice = Product.Price;
            if (price != currentPrice)
            {
                await StoreService.UpdateStoreProductPriceAsync(Guid.Parse(AuthState.StoreId!), Product.Id, new UpdateStoreProductPriceRequest { Price = price });
                await OnPriceSaved.InvokeAsync(price);
            }
            await HandleClose();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to update price for product {ProductId}", Product.Id);
        }
        finally
        {
            isSavingPrice = false;
        }
    }

    private async Task HandleClose()
    {
        await OnClose.InvokeAsync();
    }

    public void Dispose()
    {
    }
}
