using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services;
using Microsoft.AspNetCore.Components;

namespace ArggonStores.Web.Pages;

public partial class Orders
{
    [Inject]
    private ClipboardService Clipboard { get; set; } = default!;

    private string? copySummaryMessage;
    private string? copySummaryError;

    private async Task CopyOrderSummaryAsync()
    {
        if (selectedOrder is null)
            return;

        var summary = $"Pedido {selectedOrder.OrderToken} - {selectedOrder.CustomerName} - {OrderStatusDisplay.GetOrderStatusLabel(selectedOrder.Status)} - {Formatting.FormatMoney(selectedOrder.Total)}";
        try
        {
            await Clipboard.CopyTextAsync(summary);
            copySummaryMessage = "Resumen copiado.";
            copySummaryError = null;
        }
        catch (Exception)
        {
            copySummaryMessage = null;
            copySummaryError = "No se pudo copiar el resumen.";
        }
    }
}
