using ArggonStores.Shared.Products;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components;

public partial class PendingOrdersSidebar
{
    // bug #689: set by PosLayout; when true the detail/receipt overlays render
    // into the layout-root SectionOutlet instead of inside the drawer.
    [CascadingParameter(Name = "PosOverlayOutlet")]
    public bool UseOverlayOutlet { get; set; }

    [Inject]
    private ILogger<PendingOrdersSidebar> Logger { get; set; } = default!;

    private IAsyncDisposable? _escapeHandle;

    private IReadOnlyList<EcommerceOrderDto> orders = [];
    private bool isLoading = true;
    private bool loadError = false;

    // task-pos-surface-silent-failures-to-cashier: per-action failures (status
    // update, receipt fetch) must be visible to the cashier, not only logged.
    // Distinct from loadError (whole-list failure): this is a transient,
    // dismissible banner for a single failed action.
    private string? actionError;
    private ConfirmAction? confirmingAction;
    private bool isUpdating = false;

    private bool showReceiptModal = false;
    private SaleResponse? receiptSale = null;

    private bool showDetailModal = false;
    private EcommerceOrderDto? detailOrder = null;
    private TimeZoneInfo? displayZone;

    // Names the detail dialog: the visible heading is the title of this surface
    // (same convention as StorefrontWeightModal's titleId).
    private readonly string detailTitleId = $"pending-order-detail-title-{Guid.NewGuid():N}";

    private class ConfirmAction
    {
        public Guid Id { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    protected override async Task OnInitializedAsync()
    {
        // The hand-rolled order-detail overlay owns its Escape binding: priority
        // 100, only while it is open (spec keyboard-navigation-060). The receipt
        // modal is covered by Receipt.razor's own binding.
        _escapeHandle = await KeyboardShortcutService.RegisterAsync(
            new KeyBinding("Escape"),
            _ =>
            {
                // bug #689 (UX P1-2): this dispatch is the same keystroke
                // ModalDialog already closed the dialog on — consume the
                // one-shot flag and do nothing else.
                if (_escapeHandledByDialog)
                {
                    _escapeHandledByDialog = false;
                    return Task.CompletedTask;
                }
                CloseDetail();
                InvokeAsync(StateHasChanged);
                return Task.CompletedTask;
            },
            priority: 100,
            // bug #689 (UX P1-2): also claim the one Escape that ModalDialog
            // already handled, so the lower-priority POS drawer binding
            // (priority 10) doesn't close the mobile drawer on that keystroke.
            // The flag is cleared by that claim, so the next Escape reaches the
            // drawer normally (no timing window).
            canExecute: () => showDetailModal || _escapeHandledByDialog);

        await ResolveDisplayZoneAsync();

        loadError = !await Poller.RefreshAsync();
        isLoading = false;
        orders = Poller.GetPending();

        Poller.OrdersChanged += OnOrdersChanged;
        Poller.Start();
    }

    private void OnOrdersChanged()
    {
        orders = Poller.GetPending();
        loadError = false;
        StateHasChanged();
    }

    private async Task ExecuteAction(Guid orderId, string status)
    {
        actionError = null;
        try
        {
            isUpdating = true;
            await OrderService.UpdateOrderStatusAsync(orderId, status);
            confirmingAction = null;
            CloseDetail();
            loadError = !await Poller.RefreshAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error updating pending order {OrderId} status to {Status}", orderId, status);
            actionError = "No se pudo actualizar el pedido — reintentá";
        }
        finally
        {
            isUpdating = false;
        }
    }

    private void DismissActionError() => actionError = null;

    private void OpenDetail(EcommerceOrderDto order)
    {
        confirmingAction = null;
        _escapeHandledByDialog = false;
        detailOrder = order;
        showDetailModal = true;
    }

    // Idempotent on every close path (backdrop, X, Escape, ExecuteAction):
    // a reopen must always start from the plain detail view.
    // bug #689: ModalDialog raises OnClose only for Escape (in-panel keydown or
    // its document listener). keyboard.js listens on window in the bubble phase,
    // so the registry dispatch for that same keystroke always arrives after it
    // (document before window; .NET invocations run in dispatch order). The
    // one-shot flag lets this binding claim exactly that dispatch; it is
    // consumed there, and reset on reopen so it can never leak.
    private bool _escapeHandledByDialog;

    private void CloseDetailFromEscape()
    {
        if (showDetailModal)
        {
            _escapeHandledByDialog = true;
        }
        CloseDetail();
    }

    private void CloseDetail()
    {
        showDetailModal = false;
        detailOrder = null;
        confirmingAction = null;
    }

    // Capture the id + status BEFORE ExecuteAction runs (it can null both
    // detailOrder and confirmingAction): bug-pending-orders-detail-nre
    // discipline, now applied to the in-modal confirm button.
    private async Task ConfirmFromDetail()
    {
        if (detailOrder is null || confirmingAction is null)
            return;

        var orderId = detailOrder.Id;
        var status = confirmingAction.Status;
        await ExecuteAction(orderId, status);
    }

    private async Task PrintReceipt(Guid orderId)
    {
        actionError = null;
        try
        {
            var saleResult = await SaleService.GetSaleByExternalIdAsync(orderId.ToString());
            if (saleResult.Data != null)
            {
                receiptSale = saleResult.Data;
                showReceiptModal = true;
            }
            else
            {
                // Previously a silent no-op: the cashier clicked "Recibo" and
                // nothing happened at all.
                Logger.LogWarning("No sale found for external order id {OrderId}; receipt not shown", orderId);
                actionError = "No se encontró el recibo del pedido";
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error loading receipt sale for order {OrderId}", orderId);
            actionError = "No se pudo cargar el recibo del pedido";
        }
    }

    private void CloseReceipt()
    {
        showReceiptModal = false;
        receiptSale = null;
    }

    private void SetConfirmAction(Guid id, string status)
    {
        confirmingAction = new ConfirmAction { Id = id, Status = status };
    }

    private void ConfirmPay(Guid id) => SetConfirmAction(id, "Paid");
    private void ConfirmFulfill(Guid id) => SetConfirmAction(id, "Fulfilled");
    private void ConfirmCancel(Guid id) => SetConfirmAction(id, "Cancelled");

    // In-modal confirmation section (task-sidebar-confirm-in-modal): the prompt
    // carries the order context (total + customer); the wording and the button
    // follow the action (pago/entrega/cancelación, danger styling for cancel).
    // Only rendered while the modal is open, so detailOrder is non-null.
    private string ConfirmPrompt => (detailOrder, confirmingAction) is not ({ } order, { } action)
        ? string.Empty
        : action.Status switch
        {
            "Fulfilled" => $"¿Confirmar entrega de {Formatting.FormatMoney(order.Total)} — {order.CustomerName}?",
            "Cancelled" => $"¿Confirmar cancelación de {Formatting.FormatMoney(order.Total)} — {order.CustomerName}?",
            _ => $"¿Confirmar pago de {Formatting.FormatMoney(order.Total)} — {order.CustomerName}?",
        };

    private string ConfirmButtonLabel => confirmingAction?.Status switch
    {
        "Fulfilled" => "Confirmar entrega",
        "Cancelled" => "Confirmar cancelación",
        // task-pickup-cash-payment: collecting a cash pickup order is a counter
        // collection, not an online payment — the confirm button says so.
        "Paid" when IsCashOrder(detailOrder) => "Cobrar efectivo",
        _ => "Confirmar pago",
    };

    /// <summary>True when the order was placed to pay in cash at pickup
    /// (task-pickup-cash-payment): the card/modal carry the "Efectivo" chip and
    /// the Paid confirmation becomes a cash collection.</summary>
    private static bool IsCashOrder(EcommerceOrderDto? order) =>
        string.Equals(order?.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase);

    private string ConfirmButtonClass => confirmingAction?.Status == "Cancelled"
        ? "flex-1 min-h-[44px] py-2 rounded-lg bg-error text-on-error hover:bg-error/90 text-sm font-medium transition-colors"
        : "flex-1 min-h-[44px] py-2 rounded-xl bg-primary text-on-primary hover:bg-primary-container text-sm font-medium transition-colors";

    private async Task ResolveDisplayZoneAsync()
    {
        try
        {
            var storeId = Guid.TryParse(AuthState.StoreId, out var parsed) ? parsed : Guid.Empty;
            displayZone = await DateTimeZone.GetTargetZoneAsync(storeId);
        }
        catch
        {
            // Zone resolution failure: Format falls back to the service default (UTC).
        }
    }

    private string FormatTime(DateTimeOffset dateTime)
    {
        return DateTimeZone.Format(dateTime, DateTimeFormats.TimeOnly, displayZone);
    }

    public async ValueTask DisposeAsync()
    {
        if (_escapeHandle is not null)
            await _escapeHandle.DisposeAsync();

        Poller.OrdersChanged -= OnOrdersChanged;
        Poller.Stop();
    }
}
