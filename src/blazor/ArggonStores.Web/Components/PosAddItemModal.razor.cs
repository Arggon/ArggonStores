using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

using ArggonStores.Shared.Cart;
using ArggonStores.Web.Components.UI;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components;

/// <summary>
/// The POS add-to-cart modal, for both product unit types. The mode is derived
/// from <c>Product.UnitType</c> — the same rule <c>ProductSearch</c>, the Checkout
/// barcode path and <c>PosCartState</c> use — so weight and unit products share one
/// interaction contract: focus + select on open, Enter to confirm, opening at
/// <c>min(1, available stock)</c>. Only the entry semantics vary (snap grid,
/// +/- step, entry floor, kg suffix); layout lives in <see cref="PosAddItemModalLayout"/>
/// and number entry in <c>QuantityStepper</c>.
/// </summary>
public partial class PosAddItemModal
{
    [Parameter]
    public bool Show { get; set; }

    [Parameter]
    public ProductDto? Product { get; set; }

    /// <summary>Confirmed quantity: kilograms in weight mode, whole units in unit mode.</summary>
    [Parameter]
    public EventCallback<decimal> OnConfirm { get; set; }

    [Parameter]
    public EventCallback OnCancel { get; set; }

    [Inject] private IKeyboardShortcutService KeyboardShortcutService { get; set; } = default!;
    [Inject] private ICartState CartState { get; set; } = default!;
    [Inject] private IJSRuntime JsRuntime { get; set; } = default!;

    // One DOM id for one modal: the label, the input and the tests all address it.
    private static readonly string inputId = "pos-add-item-quantity";

    private IAsyncDisposable? _shortcutHandle;
    private QuantityStepper? stepper;
    private readonly PendingFocus focusStepper = new();
    private decimal draft;
    private bool wasShowing;
    private Guid? lastProductId;

    // --- Mode (derived from the product, never passed in) -------------------

    private bool isWeight => Product?.UnitType == CartItem.UnitTypeWeight;
    private string unitType => isWeight ? CartItem.UnitTypeWeight : CartItem.UnitTypeUnit;
    private string stepperLabel => isWeight ? "Seleccionar Peso (kg)" : "Ajustar Cantidad";
    private string unitPriceSuffix => isWeight ? "/ kg" : "";
    private string? unitSuffix => isWeight ? "kg" : null;

    /// <summary>Canonical snap grid the stepper commits onto.</summary>
    private decimal step => isWeight ? CartItem.MinWeightQuantity : CartItem.UnitQuantityStep;

    /// <summary>Convenience step for the +/- buttons (0.1 kg vs 1 unit).</summary>
    private decimal buttonStep => isWeight ? 0.1m : CartItem.UnitQuantityStep;

    /// <summary>Lowest value the stepper may hold: 0 kg (the − control never goes
    /// below zero, spec weight-entry-input-138) or 1 unit.</summary>
    private decimal stepperFloor => isWeight ? 0m : CartItem.UnitQuantityStep;

    /// <summary>Lowest quantity the modal will confirm: a positive weight on the
    /// 0.01 kg grid, or a whole unit.</summary>
    private decimal entryFloor => isWeight ? CartItem.MinWeightQuantity : CartItem.UnitQuantityStep;

    // --- Stock & draft -------------------------------------------------------

    private decimal unitPrice => Product?.Price ?? 0;
    private decimal estimatedSubtotal => draft * unitPrice;

    private decimal inCartQuantity => Product == null ? 0
        : isWeight
            // Weight lines only: lines without a Weight contribute nothing.
            ? CartQuantityMath.ReservedWeightFor(CartState.Items, Product.Id, CartItem.UnitTypeWeight)
            // Unit lines only, floored so a stray fractional value never inflates
            // the reservation (same floor the unit modal applied before the merge).
            : Math.Floor(CartQuantityMath.ReservedQuantityFor(CartState.Items, Product.Id, CartItem.UnitTypeUnit));

    /// <summary>Product stock (unit stock floored — you cannot hold a fraction of a
    /// unit) minus what the cart already reserves, never negative.</summary>
    private decimal availableStock => Product == null ? 0
        : Math.Max(0, (isWeight ? Product.Stock : Math.Floor(Product.Stock)) - inCartQuantity);

    private decimal maxQuantity => availableStock;

    /// <summary>Clamped so <c>Min ≤ Max</c> always: <c>Math.Clamp</c> throws when it
    /// is not, which a fully-in-cart product (available 0) would otherwise hit in
    /// unit mode. Both +/- buttons end up disabled there.</summary>
    private decimal stepperMin => Math.Min(stepperFloor, maxQuantity);

    private bool inStock => availableStock > 0;

    private bool canAdd => draft >= entryFloor && draft <= maxQuantity;

    /// <summary>Defensive only: the stepper clamps committed values at Max, so an
    /// over-stock draft is unreachable through the UI and can only happen when the
    /// available stock shrinks between renders.</summary>
    private string? errorMessage => draft > maxQuantity
        ? $"Stock insuficiente. Disponible: {Formatting.FormatQuantity(availableStock, unitType)}"
        : null;

    /// <summary>
    /// Value the modal opens with: 1 when at least a full unit/kilo is available,
    /// otherwise whatever is left on the entry grid (0 when out of stock), so the
    /// default is always a valid, ready-to-confirm quantity.
    /// </summary>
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

            // An opening blocked by availability (inStock false — nothing sellable
            // left after the cart's reservation) is an up-front refusal that never
            // reaches AddItem, and it can stay open-and-blocked without any user
            // action to observe. The Product param is freshly fetched stock, so
            // converge the existing line's recorded snapshot here
            // (task-snapshot-refresh-upfront-paths): no line or an already-fresh
            // snapshot keeps it the pinned no-op. The whole mutation runs on the
            // gate and cannot throw; the discard avoids blocking OnParametersSet.
            if (Product != null && !inStock)
            {
                _ = CartState.RefreshStockSnapshot(Product);
            }
        }

        wasShowing = Show;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Focus + select the stepper's rendered input so the first keystroke
        // replaces the default value instead of appending to it. Null-guard: the
        // stepper ref is only set once it has rendered.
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
