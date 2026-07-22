using Microsoft.JSInterop;
using ArggonStores.Shared;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class ReceiptPrintService : IReceiptPrintService
{
    private readonly IJSRuntime _js;
    private IJSObjectReference? _module;
    private bool _webUsbSupported;

    public ReceiptPrintService(IJSRuntime js)
    {
        _js = js;
    }

    public bool CanPrintThermally()
    {
        return _webUsbSupported;
    }

    public async Task PrintThermalAsync(SaleResponse sale, StoreDto store)
    {
        try
        {
            _module = await _js.InvokeAsync<IJSObjectReference>("import", "./js/receipt-print.js");

            _webUsbSupported = await _module.InvokeAsync<bool>("isWebUsbSupported");
            if (!_webUsbSupported)
                throw new InvalidOperationException("WebUSB no está disponible en este navegador. Usa Chrome o Edge.");

            var device = await _module.InvokeAsync<object>("discoverPrinter");
            if (device is null)
                throw new InvalidOperationException("No se seleccionó ninguna impresora.");

            var receiptData = new
            {
                storeName = store.Name,
                storeAddress = store.Address,
                storePhone = store.Phone,
                receiptNumber = sale.ReceiptNumber,
                date = sale.CreatedAt.ToString("yyyy-MM-dd HH:mm"),
                cashierName = sale.CashierName,
                paymentMethod = sale.PaymentMethod,
                cashTendered = sale.CashTendered,
                changeGiven = sale.ChangeGiven,
                subTotal = sale.SubTotal,
                taxTotal = sale.TaxTotal,
                total = sale.Total,
                footerMessage = store.FooterMessage,
                items = sale.Items.Select(i => new
                {
                    name = i.ProductName,
                    quantity = i.Quantity,
                    weight = i.Weight,
                    unitPrice = i.UnitPrice,
                    lineTotal = i.LineTotal
                }).ToList()
            };

            await _module.InvokeVoidAsync("printReceipt", device, receiptData);
        }
        finally
        {
            if (_module is not null)
            {
                try { await _module.DisposeAsync(); } catch { }
            }
        }
    }
}
