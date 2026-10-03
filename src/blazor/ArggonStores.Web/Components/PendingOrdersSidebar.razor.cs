using ArggonStores.Shared.Products;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components;

public partial class PendingOrdersSidebar
{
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
                CloseDetail();
                InvokeAsync(StateHasChanged);
                return Task.CompletedTask;
            },
            priority: 100,
            canExecute: () => showDetailModal);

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
            loadError = !await Poller.RefreshAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error updating pending order {OrderId} status to {Status}", orderId, status);
            actionError = "No se pudo actualizar el pedido — reintente";
        }
        finally
        {
            isUpdating = false;
        }
    }

    private void DismissActionError() => actionError = null;

    private void OpenDetail(EcommerceOrderDto order)
    {
        detailOrder = order;
        showDetailModal = true;
    }

    private void CloseDetail()
    {
        showDetailModal = false;
        detailOrder = null;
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

    private async Task DetailAndConfirm(Guid id, string status)
    {
        CloseDetail();
        SetConfirmAction(id, status);
    }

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
