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

    private decimal modalPriceValue;
    private bool isSavingPrice = false;
    private ElementReference priceModalInputRef;
    private bool shouldFocusPriceInput;

    protected override void OnParametersSet()
    {
        if (IsOpen && Product != null)
        {
            modalPriceValue = Product.Price;
            shouldFocusPriceInput = true;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (shouldFocusPriceInput)
        {
            shouldFocusPriceInput = false;
            await JsRuntime.FocusAndSelectAsync(priceModalInputRef);
        }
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

        isSavingPrice = true;
        try
        {
            var currentPrice = Product.Price;
            if (modalPriceValue != currentPrice)
            {
                await StoreService.UpdateStoreProductPriceAsync(Guid.Parse(AuthState.StoreId!), Product.Id, new UpdateStoreProductPriceRequest { Price = modalPriceValue });
                await OnPriceSaved.InvokeAsync(modalPriceValue);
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
