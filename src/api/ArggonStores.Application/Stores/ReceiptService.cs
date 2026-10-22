using ArggonStores.Application.Common;
using ArggonStores.Application.Stores;
using ArggonStores.Domain;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared;
using ArggonStores.Shared.Payment;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Globalization;

namespace ArggonStores.Application.Stores;

public class ReceiptService : IReceiptService
{
    private readonly ISaleRepository _saleRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IProductRepository _productRepository;
    private readonly IStoreProductPriceResolver _priceResolver;
    private readonly ITaxPolicy _taxPolicy;
    private readonly IMemoryCache _cache;
    private readonly string _currencySymbol;

    public ReceiptService(
        ISaleRepository saleRepository,
        IStoreRepository storeRepository,
        IProductRepository productRepository,
        IStoreProductPriceResolver priceResolver,
        ITaxPolicy taxPolicy,
        IMemoryCache cache,
        IOptions<PosSettings> posSettings)
    {
        _saleRepository = saleRepository;
        _storeRepository = storeRepository;
        _productRepository = productRepository;
        _priceResolver = priceResolver;
        _taxPolicy = taxPolicy;
        _cache = cache;
        _currencySymbol = posSettings.Value.CurrencySymbol;
    }

    public async Task<byte[]> GenerateReceiptPdfAsync(Guid saleId, Guid storeId, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"receipt-pdf-{saleId}";
        if (_cache.TryGetValue<byte[]>(cacheKey, out var cached))
            return cached!;

        var sale = await _saleRepository.GetWithItemsAsync(saleId, cancellationToken);
        if (sale is null || sale.StoreId != storeId)
            return [];

        var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
        if (store is null)
            return [];

        var pdf = BuildReceiptPdf(sale, store, _currencySymbol);

        _cache.Set(cacheKey, pdf, TimeSpan.FromHours(24));
        return pdf;
    }

    public void InvalidateCache(Guid saleId)
    {
        _cache.Remove($"receipt-pdf-{saleId}");
    }

    private static byte[] BuildReceiptPdf(Domain.Entities.Sale sale, Domain.Entities.Store store, string currencySymbol)
    {
        var isPreview = sale.ReceiptNumber == "PREVIEW";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A6);
                page.Margin(5, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontSize(8).FontFamily("Arial"));

                page.Content().Column(col =>
                {
                    col.Spacing(2);

                    if (isPreview)
                    {
                        col.Item().Background(Colors.Yellow.Lighten4).Padding(3).AlignCenter().Text(text =>
                        {
                            text.Span("SOLO VISTA PREVIA — VENTA NO REGISTRADA").FontSize(7).Bold().FontColor(Colors.Red.Medium);
                        });
                    }

                    col.Item().AlignCenter().Text(store.Name).Bold().FontSize(12);
                    foreach (var line in ReceiptIssuerLines.Build(store))
                        col.Item().AlignCenter().Text(line).FontSize(7);
                    col.Item().AlignCenter().Text(ReceiptIssuerLines.NonFiscalLegend).FontSize(7).Bold();
                    col.Item().LineHorizontal(0.5f);

                    col.Item().Text(text =>
                    {
                        text.Span("Recibo: ").Bold();
                        text.Span(sale.ReceiptNumber);
                    });
                    col.Item().Text(text =>
                    {
                        text.Span("Fecha: ").Bold();
                        text.Span(sale.CreatedAt.ToString("yyyy-MM-dd HH:mm"));
                    });
                    col.Item().Text(text =>
                    {
                        text.Span("Cajero: ").Bold();
                        text.Span(sale.CashierName);
                    });
                    foreach (var (label, value) in ReceiptCustomerLines.Build(sale.CustomerName, sale.CustomerDocument))
                    {
                        col.Item().Text(text =>
                        {
                            text.Span(label).Bold();
                            text.Span(value);
                        });
                    }

                    col.Item().LineHorizontal(0.5f);

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(4);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(2);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Text("Cant").Bold().FontSize(7);
                            header.Cell().AlignLeft().Text("Producto").Bold().FontSize(7);
                            header.Cell().AlignRight().Text("Precio").Bold().FontSize(7);
                            header.Cell().AlignRight().Text("Total").Bold().FontSize(7);
                        });

                        foreach (var item in sale.Items)
                        {
                            var desc = item.ProductName;
                            if (item.Weight.HasValue)
                                desc += $" {item.Weight.Value.ToString("0.###", CultureInfo.InvariantCulture)}kg";

                            table.Cell().Text(item.Quantity.ToString("0.###", CultureInfo.InvariantCulture)).FontSize(7);
                            table.Cell().AlignLeft().Text(desc).FontSize(7);
                            table.Cell().AlignRight().Text(ReceiptFormatting.FormatMoney(item.UnitPrice, currencySymbol)).FontSize(7);
                            table.Cell().AlignRight().Text(ReceiptFormatting.FormatMoney(item.LineTotal, currencySymbol)).FontSize(7);
                        }
                    });

                    col.Item().LineHorizontal(0.5f);

                    col.Item().AlignRight().Text(text =>
                    {
                        text.Span("Subtotal:     ").FontSize(8);
                        text.Span(ReceiptFormatting.FormatMoney(sale.SubTotal, currencySymbol)).FontSize(8);
                    });
                    col.Item().AlignRight().Text(text =>
                    {
                        text.Span("Impuesto:     ").FontSize(8);
                        text.Span(ReceiptFormatting.FormatMoney(sale.TaxTotal, currencySymbol)).FontSize(8);
                    });
                    col.Item().AlignRight().Text(text =>
                    {
                        text.Span("TOTAL:        ").Bold().FontSize(10);
                        text.Span(ReceiptFormatting.FormatMoney(sale.Total, currencySymbol)).Bold().FontSize(10);
                    });

                    col.Item().LineHorizontal(0.5f);

                    col.Item().Text(text =>
                    {
                        text.Span("Método de pago: ").Bold().FontSize(7);
                        text.Span(PaymentMethodHelper.GetSpanishLabel(sale.PaymentMethod.ToString())).FontSize(7);
                    });

                    if (sale.PaymentMethod == PaymentMethod.Cash)
                    {
                        col.Item().Text(text =>
                        {
                            text.Span("Efectivo:     ").FontSize(7);
                            text.Span(ReceiptFormatting.FormatMoney(sale.CashTendered, currencySymbol)).FontSize(7);
                        });
                        col.Item().Text(text =>
                        {
                            text.Span("Cambio:       ").FontSize(7);
                            text.Span(ReceiptFormatting.FormatMoney(sale.ChangeGiven, currencySymbol)).FontSize(7);
                        });
                    }

                    col.Item().LineHorizontal(0.5f);

                    col.Item().Column(qrSection =>
                    {
                        qrSection.Spacing(2);

                        var qrBytes = GenerateQrCode($"{store.Id}/{sale.ReceiptNumber}");
                        if (qrBytes is not null)
                        {
                            qrSection.Item().AlignCenter().Width(35, Unit.Millimetre).Image(qrBytes);
                        }

                        qrSection.Item().PaddingTop(1).AlignCenter().Text(store.FooterMessage ?? "¡Gracias por tu compra!").FontSize(7).Italic();
                    });
                });
            });
        }).GeneratePdf();
    }

    public async Task<byte[]> GenerateReceiptPreviewPdfAsync(Guid storeId, CreateSaleRequest request, string cashierName, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
        if (store is null)
            return [];

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = (await _productRepository.GetByIdsAsync(productIds, cancellationToken)).ToDictionary(p => p.Id);

        var resolvedPrices = await _priceResolver.GetPricesAsync(productIds, storeId, cancellationToken);

        // Tax kill-switch (task-flag-disable-taxes): the preview recomputes the tax
        // base from the LIVE product rate, so the same flag that zeroes new sales
        // gates it here. The final PDF (GenerateReceiptPdfAsync) keeps printing the
        // sale's stored TaxTotal and is deliberately untouched.
        var taxesEnabled = _taxPolicy.TaxesEnabled;

        var saleItems = new List<SaleItem>();
        decimal subtotal = 0m;
        decimal taxBase = 0m;

        foreach (var reqItem in request.Items)
        {
            if (!products.TryGetValue(reqItem.ProductId, out var product))
                continue;

            var unitPrice = resolvedPrices.GetValueOrDefault(reqItem.ProductId);
            if (unitPrice <= 0)
            {
                throw new DomainValidationException($"Product {product.Name} has no price configured for this store.");
            }

            var qty = product.UnitType == UnitType.Weight && reqItem.Weight.HasValue
                ? reqItem.Weight.Value
                : reqItem.Quantity;
            var lineTotal = Money.Round(unitPrice * qty);
            subtotal += lineTotal;
            taxBase += lineTotal * (taxesEnabled ? product.TaxRate : 0m);

            saleItems.Add(new SaleItem(
                Guid.NewGuid(),
                product.Id,
                product.Name,
                product.Barcode,
                unitPrice,
                qty,
                taxesEnabled ? product.TaxRate : 0m,
                product.UnitType == UnitType.Weight ? qty : null));
        }

        subtotal = Money.Round(subtotal);
        var taxTotal = Money.Round(taxBase);
        var total = Money.Round(subtotal + taxTotal);
        var isCashPayment = request.PaymentMethod is null or "cash";
        var cashTendered = Money.Round(request.CashTendered);
        var changeGiven = isCashPayment && cashTendered >= total
            ? Money.Round(cashTendered - total)
            : 0m;

        var previewSale = new Sale(
            Guid.Empty,
            Guid.Empty,
            storeId,
            "PREVIEW",
            null,
            cashierName,
            subtotal,
            taxTotal,
            total,
            cashTendered,
            changeGiven,
            SaleStatus.Completed,
            DateTime.UtcNow,
            paymentMethod: ParsePaymentMethod(request.PaymentMethod));
        previewSale.Items = saleItems;

        return BuildReceiptPdf(previewSale, store, _currencySymbol);
    }

    private static PaymentMethod ParsePaymentMethod(string? value) =>
        Enum.TryParse<PaymentMethod>(value, ignoreCase: true, out var parsed)
            ? parsed
            : PaymentMethod.Cash;

    private static byte[]? GenerateQrCode(string data)
    {
        try
        {
            using var generator = new QRCodeGenerator();
            var qrData = generator.CreateQrCode(data, QRCodeGenerator.ECCLevel.Q);
            using var qrCode = new PngByteQRCode(qrData);
            return qrCode.GetGraphic(4);
        }
        catch
        {
            return null;
        }
    }
}
