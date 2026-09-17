using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Inventory;

namespace ArggonStores.Web.Components.Inventory;

public partial class InventoryStockModal : ComponentBase
{
    [Inject] private IStoreInventoryClientService StoreService { get; set; } = default!;
    [Inject] private IAuthState AuthState { get; set; } = default!;
    [Inject] private ILogger<InventoryStockModal> Logger { get; set; } = default!;
    [Inject] private IJSRuntime JsRuntime { get; set; } = default!;

    [Parameter] public bool IsOpen { get; set; }
    [Parameter] public ProductDto? Product { get; set; }
    [Parameter] public EventCallback OnClose { get; set; }
    [Parameter] public EventCallback<decimal> OnStockSaved { get; set; }

    private string modalStockInput = "";
    private bool isSavingStock = false;
    private ElementReference stockModalInputRef;
    private bool shouldFocusStockInput;

    protected override void OnParametersSet()
    {
        if (IsOpen && Product != null)
        {
            modalStockInput = Formatting.FormatQuantityInput(Product.Stock, Product.UnitType);
            shouldFocusStockInput = true;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (shouldFocusStockInput)
        {
            shouldFocusStockInput = false;
            await JsRuntime.FocusAndSelectAsync(stockModalInputRef);
        }
    }

    private async Task HandleStockModalKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Enter")
        {
            await SaveStockFromModal();
        }
        else if (e.Key == "Escape")
        {
            await HandleClose();
        }
    }

    private async Task SaveStockFromModal()
    {
        if (Product == null) return;

        isSavingStock = true;
        try
        {
            if (!decimal.TryParse(modalStockInput, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedStock))
            {
                modalStockInput = Formatting.FormatQuantityInput(Product.Stock, Product.UnitType);
                return;
            }

            var normalizedStock = NormalizeStock(parsedStock, Product.UnitType);
            if (normalizedStock != Product.Stock)
            {
                await StoreService.UpdateInventoryAsync(Guid.Parse(AuthState.StoreId!), Product.Id, new UpdateInventoryDto { Stock = normalizedStock, MinStock = Product.MinStock });
                await OnStockSaved.InvokeAsync(normalizedStock);
            }
            await HandleClose();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to update stock for product {ProductId}", Product.Id);
        }
        finally
        {
            isSavingStock = false;
        }
    }

    private async Task HandleClose()
    {
        await OnClose.InvokeAsync();
    }

    private static decimal NormalizeStock(decimal value, string unitType)
        => unitType == "Weight" ? Math.Round(value, 3, MidpointRounding.AwayFromZero) : Math.Round(value, 0, MidpointRounding.AwayFromZero);

    public void Dispose()
    {
    }
}
