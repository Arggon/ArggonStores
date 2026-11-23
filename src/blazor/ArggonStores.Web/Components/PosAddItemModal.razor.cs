using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

using ArggonStores.Shared.Cart;
using ArggonStores.Web.Components.UI;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components;










public partial class PosAddItemModal
{
    [Parameter]
    public bool Show { get; set; }

    [Parameter]
    public ProductDto? Product { get; set; }


    [Parameter]
    public EventCallback<decimal> OnConfirm { get; set; }

    [Parameter]
    public EventCallback OnCancel { get; set; }

    [Inject] private IKeyboardShortcutService KeyboardShortcutService { get; set; } = default!;
    [Inject] private ICartState CartState { get; set; } = default!;
    [Inject] private IJSRuntime JsRuntime { get; set; } = default!;


    private static readonly string inputId = "pos-add-item-quantity";

    private IAsyncDisposable? _shortcutHandle;
    private QuantityStepper? stepper;
    private readonly PendingFocus focusStepper = new();
    private decimal draft;
    private bool wasShowing;
    private Guid? lastProductId;



    private bool isWeight => Product?.UnitType == CartItem.UnitTypeWeight;
    private string unitType => isWeight ? CartItem.UnitTypeWeight : CartItem.UnitTypeUnit;
    private string stepperLabel => isWeight ? "Seleccionar peso (kg)" : "Ajustar cantidad";
    private string unitPriceSuffix => isWeight ? "/ kg" : "";
    private string? unitSuffix => isWeight ? "kg" : null;


    private decimal step => isWeight ? CartItem.MinWeightQuantity : CartItem.UnitQuantityStep;


    private decimal buttonStep => isWeight ? 0.1m : CartItem.UnitQuantityStep;



    private decimal stepperFloor => isWeight ? 0m : CartItem.UnitQuantityStep;



    private decimal entryFloor => isWeight ? CartItem.MinWeightQuantity : CartItem.UnitQuantityStep;



    private decimal unitPrice => Product?.Price ?? 0;
    private decimal estimatedSubtotal => draft * unitPrice;

    private decimal inCartQuantity => Product == null ? 0
        : isWeight

            ? CartQuantityMath.ReservedWeightFor(CartState.Items, Product.Id, CartItem.UnitTypeWeight)


            : Math.Floor(CartQuantityMath.ReservedQuantityFor(CartState.Items, Product.Id, CartItem.UnitTypeUnit));



    private decimal availableStock => Product == null ? 0
        : Math.Max(0, (isWeight ? Product.Stock : Math.Floor(Product.Stock)) - inCartQuantity);

    private decimal maxQuantity => availableStock;




    private decimal stepperMin => Math.Min(stepperFloor, maxQuantity);

    private bool inStock => availableStock > 0;

    private bool canAdd => draft >= entryFloor && draft <= maxQuantity;




    private string? errorMessage => draft > maxQuantity
        ? $"Stock insuficiente. Disponible: {Formatting.FormatQuantity(availableStock, unitType)}"
        : null;






    private decimal OpeningValue()
    {
        if (Product == null || availableStock <= 0)
        {
            return 0m;
        }

        var onGrid = isWeight
            ? Math.Floor(availableStock / step) * step
            : Math.Floor(availableStock);
        return Math.Min(1m, onGrid);
    }

    protected override void OnParametersSet()
    {
        var productChanged = Product?.Id != lastProductId;
        var opening = Show && !wasShowing;

        if (opening || (Show && productChanged))
        {
            draft = OpeningValue();
            focusStepper.Request();
            lastProductId = Product?.Id;









            if (Product != null && !inStock)
            {
                _ = CartState.RefreshStockSnapshot(Product);
            }
        }

        wasShowing = Show;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {



        await focusStepper.RunAsync(() => stepper is null
            ? Task.CompletedTask
            : JsRuntime.FocusAndSelectAsync(stepper.InputElement));
    }

    private void HandleDraftChanged(decimal value) => draft = value;

    private async Task HandleAdd()
    {
        if (!canAdd)
        {
            return;
        }

        await OnConfirm.InvokeAsync(draft);
    }

    private async Task OnCancelInternal()
    {
        await OnCancel.InvokeAsync();
    }

    private void OnCartStateChanged() => InvokeAsync(StateHasChanged);

    protected override async Task OnInitializedAsync()
    {
        CartState.OnChange += OnCartStateChanged;
        _shortcutHandle = await KeyboardShortcutService.RegisterAsync(
            new KeyBinding("Escape"),
            async _ => await OnCancelInternal(),
            priority: 100,
            canExecute: () => Show);
    }

    public async ValueTask DisposeAsync()
    {
        CartState.OnChange -= OnCartStateChanged;
        if (_shortcutHandle != null)
        {
            await _shortcutHandle.DisposeAsync();
        }
    }
}
