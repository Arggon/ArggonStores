using ArggonStores.Shared.Products;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components;

public partial class PendingOrdersSidebar
{


    [CascadingParameter(Name = "PosOverlayOutlet")]
    public bool UseOverlayOutlet { get; set; }

    [Inject]
    private ILogger<PendingOrdersSidebar> Logger { get; set; } = default!;

    private IAsyncDisposable? _escapeHandle;

    private IReadOnlyList<EcommerceOrderDto> orders = [];
    private bool isLoading = true;
    private bool loadError = false;





    private string? actionError;
    private ConfirmAction? confirmingAction;
    private bool isUpdating = false;

    private bool showReceiptModal = false;
    private SaleResponse? receiptSale = null;

    private bool showDetailModal = false;
    private EcommerceOrderDto? detailOrder = null;
    private TimeZoneInfo? displayZone;



    private readonly string detailTitleId = $"pending-order-detail-title-{Guid.NewGuid():N}";

    private class ConfirmAction
    {
        public Guid Id { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    protected override async Task OnInitializedAsync()
    {



        _escapeHandle = await KeyboardShortcutService.RegisterAsync(
            new KeyBinding("Escape"),
            _ =>
            {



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


        "Paid" when IsCashOrder(detailOrder) => "Cobrar efectivo",
        _ => "Confirmar pago",
    };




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
