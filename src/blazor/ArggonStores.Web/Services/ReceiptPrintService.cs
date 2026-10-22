using Microsoft.JSInterop;
using Microsoft.Extensions.Logging;
using ArggonStores.Shared;
using ArggonStores.Shared.Payment;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class ReceiptPrintService : IReceiptPrintService
{
    private readonly IJSRuntime _js;
    private readonly IDateTimeZoneService _dateTimeZone;
    private readonly ILogger<ReceiptPrintService> _logger;
    private IJSObjectReference? _module;
    private bool _webUsbSupported;

    public ReceiptPrintService(IJSRuntime js, IDateTimeZoneService dateTimeZone, ILogger<ReceiptPrintService> logger)
    {
        _js = js;
        _dateTimeZone = dateTimeZone;
        _logger = logger;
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
                throw new InvalidOperationException("WebUSB no está disponible en este navegador. Usá Chrome o Edge.");

            object? device = null;
            try
            {
                device = await _module.InvokeAsync<object>("discoverPrinter");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Thermal printer discovery failed for receipt {ReceiptNumber}", sale.ReceiptNumber);
                throw new InvalidOperationException("No se seleccionó ninguna impresora. Conectá una impresora térmica por USB e intentá de nuevo.", ex);
            }

            if (device is null)
                throw new InvalidOperationException("No se encontró ninguna impresora térmica compatible.");

            var displayZone = await ResolveZoneAsync(store.Id);

            var receiptData = new
            {
                storeName = store.Name,
                storeAddress = store.Address,
                storePhone = store.Phone,
                fiscalLines = ReceiptFiscalLines.Build(store),
                nonFiscalLegend = ReceiptFiscalLines.NonFiscalLegend,
                receiptNumber = sale.ReceiptNumber,
                date = FormatReceiptDate(sale.CreatedAt, displayZone),
                cashierName = sale.CashierName,
                paymentMethod = sale.PaymentMethod,
                // Same Spanish vocabulary as the UI/PDF receipt (bug-receipt-cash-label-spanish);
                // the raw value stays in `paymentMethod` because receipt-print.js branches on it.
                paymentMethodLabel = PaymentMethodHelper.GetSpanishLabel(sale.PaymentMethod),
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

            try
            {
                await _module.InvokeVoidAsync("printReceipt", device, receiptData);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Thermal print failed for receipt {ReceiptNumber}", sale.ReceiptNumber);
                throw new InvalidOperationException("Error al imprimir. Verificá que la impresora esté conectada y encendida.", ex);
            }
        }
        finally
        {
            if (_module is not null)
            {
                try { await _module.DisposeAsync(); }
                catch
                {
                    // Deliberate swallow: JS interop is unavailable after teardown; see ASP.NET Core
                    // docs guidance on JSDisconnectedException during disposal.
                }
            }
        }
    }

    private async Task<TimeZoneInfo> ResolveZoneAsync(Guid storeId)
    {
        try
        {
            return await _dateTimeZone.GetTargetZoneAsync(storeId);
        }
        catch
        {
            // Deliberate swallow: zone resolution failure falls back to UTC so the
            // receipt still prints with the service default time zone.
            return TimeZoneInfo.Utc;
        }
    }

    private string FormatReceiptDate(DateTimeOffset createdAt, TimeZoneInfo zone)
        => _dateTimeZone.Format(ToUtc(createdAt), DateTimeFormats.ReceiptDateTime, zone);

    private static DateTimeOffset ToUtc(DateTimeOffset value) => value.ToUniversalTime();
}
