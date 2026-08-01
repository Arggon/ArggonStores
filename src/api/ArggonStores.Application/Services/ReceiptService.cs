using ArggonStores.Application.Abstractions;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared;
using Microsoft.Extensions.Caching.Memory;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ArggonStores.Application.Services;

public class ReceiptService : IReceiptService
{
    private readonly ISaleRepository _saleRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IProductRepository _productRepository;
    private readonly IStoreProductPriceResolver _priceResolver;
    private readonly IMemoryCache _cache;

    public ReceiptService(
        ISaleRepository saleRepository,
        IStoreRepository storeRepository,
        IProductRepository productRepository,
        IStoreProductPriceResolver priceResolver,
        IMemoryCache cache)
    {
        _saleRepository = saleRepository;
        _storeRepository = storeRepository;
        _productRepository = productRepository;
        _priceResolver = priceResolver;
        _cache = cache;
    }

    public async Task<byte[]> GenerateReceiptPdfAsync(Guid saleId, Guid storeId)
    {
        var cacheKey = $"receipt-pdf-{saleId}";
        if (_cache.TryGetValue<byte[]>(cacheKey, out var cached))
            return cached!;

        var sale = await _saleRepository.GetWithItemsAsync(saleId);
        if (sale is null || sale.StoreId != storeId)
            return [];

        var store = await _storeRepository.GetByIdAsync(storeId);
        if (store is null)
            return [];

        var pdf = BuildReceiptPdf(sale, store);

        _cache.Set(cacheKey, pdf, TimeSpan.FromHours(24));
        return pdf;
    }

    public Task InvalidateCacheAsync(Guid saleId)
    {
        _cache.Remove($"receipt-pdf-{saleId}");
        return Task.CompletedTask;
    }

    private static byte[] BuildReceiptPdf(Domain.Entities.Sale sale, Domain.Entities.Store store)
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
                    col.Item().AlignCenter().Text(store.Address).FontSize(7);
                    if (!string.IsNullOrWhiteSpace(store.Phone))
                        col.Item().AlignCenter().Text($"Tel: {store.Phone}").FontSize(7);
                    col.Item().AlignCenter().Text($"RNC: {store.Subdomain}").FontSize(7);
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
                                desc += $" {item.Weight.Value}kg";

                            table.Cell().Text(item.Quantity.ToString("0.##")).FontSize(7);
                            table.Cell().AlignLeft().Text(desc).FontSize(7);
                            table.Cell().AlignRight().Text($"${item.UnitPrice:N2}").FontSize(7);
                            table.Cell().AlignRight().Text($"${item.LineTotal:N2}").FontSize(7);
                        }
                    });

                    col.Item().LineHorizontal(0.5f);

                    col.Item().AlignRight().Text(text =>
                    {
                        text.Span("Subtotal:     ").FontSize(8);
                        text.Span($"${sale.SubTotal:N2}").FontSize(8);
                    });
                    col.Item().AlignRight().Text(text =>
                    {
                        text.Span("Impuesto:     ").FontSize(8);
                        text.Span($"${sale.TaxTotal:N2}").FontSize(8);
                    });
                    col.Item().AlignRight().Text(text =>
                    {
                        text.Span("TOTAL:        ").Bold().FontSize(10);
                        text.Span($"${sale.Total:N2}").Bold().FontSize(10);
                    });

                    col.Item().LineHorizontal(0.5f);

                    col.Item().Text(text =>
                    {
                        text.Span("Método de pago: ").Bold().FontSize(7);
                        text.Span(sale.PaymentMethod ?? "Efectivo").FontSize(7);
                    });

                    if (sale.PaymentMethod is null or "Cash" or "Efectivo" or "cash")
                    {
                        col.Item().Text(text =>
                        {
                            text.Span("Efectivo:     ").FontSize(7);
                            text.Span($"${sale.CashTendered:N2}").FontSize(7);
                        });
                        col.Item().Text(text =>
                        {
                            text.Span("Cambio:       ").FontSize(7);
                            text.Span($"${sale.ChangeGiven:N2}").FontSize(7);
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

                        qrSection.Item().PaddingTop(1).AlignCenter().Text(store.FooterMessage ?? "Gracias por su compra").FontSize(7).Italic();
                    });
                });
            });
        }).GeneratePdf();
    }

    public async Task<byte[]> GenerateReceiptPreviewPdfAsync(Guid storeId, CreateSaleRequest request, string cashierName)
    {
        var store = await _storeRepository.GetByIdAsync(storeId);
        if (store is null)
            return [];

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var allProducts = await _productRepository.GetAllAsync();
        var products = allProducts.Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);

        var resolvedPrices = await _priceResolver.GetPricesAsync(productIds, storeId);

        var saleItems = new List<SaleItem>();
        decimal subtotal = 0m;
        decimal taxBase = 0m;

        foreach (var reqItem in request.Items)
        {
            if (!products.TryGetValue(reqItem.ProductId, out var product))
                continue;

            var unitPrice = resolvedPrices.GetValueOrDefault(reqItem.ProductId, product.Price);
            var qty = product.UnitType == UnitType.Weight && reqItem.Weight.HasValue
                ? reqItem.Weight.Value
                : reqItem.Quantity;
            var lineTotal = RoundMoney(unitPrice * qty);
            subtotal += lineTotal;
            taxBase += lineTotal * product.TaxRate;

            saleItems.Add(new SaleItem
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                ProductName = product.Name,
                Barcode = product.Barcode,
                UnitPrice = unitPrice,
                Quantity = qty,
                TaxRate = product.TaxRate,
                LineTotal = lineTotal,
                Weight = product.UnitType == UnitType.Weight ? qty : null
            });
        }

        subtotal = RoundMoney(subtotal);
        var taxTotal = RoundMoney(taxBase);
        var total = RoundMoney(subtotal + taxTotal);
        var isCashPayment = request.PaymentMethod is null or "cash";
        var cashTendered = RoundMoney(request.CashTendered);
        var changeGiven = isCashPayment && cashTendered >= total
            ? RoundMoney(cashTendered - total)
            : 0m;

        var previewSale = new Sale
        {
            Id = Guid.Empty,
            StoreId = storeId,
            ReceiptNumber = "PREVIEW",
            CashierName = cashierName,
            SubTotal = subtotal,
            TaxTotal = taxTotal,
            Total = total,
            CashTendered = cashTendered,
            ChangeGiven = changeGiven,
            Status = SaleStatus.Completed,
            CreatedAt = DateTime.UtcNow,
            PaymentMethod = request.PaymentMethod ?? "cash",
            Items = saleItems
        };

        return BuildReceiptPdf(previewSale, store);
    }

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

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}
