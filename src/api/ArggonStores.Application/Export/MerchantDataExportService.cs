using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Shared.Export;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Export;

public sealed class MerchantDataExportService : IMerchantDataExportService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IMerchantDataExportRepository _repository;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly IStoreAccessEvaluator _accessEvaluator;
    private readonly BillingOptions _billing;
    private readonly TimeProvider _time;
    private readonly ILogger<MerchantDataExportService> _logger;

    public MerchantDataExportService(
        IMerchantDataExportRepository repository,
        IStoreSubscriptionRepository subscriptions,
        IStoreAccessEvaluator accessEvaluator,
        IOptions<BillingOptions> billing,
        ILogger<MerchantDataExportService> logger,
        TimeProvider? time = null)
    {
        _repository = repository;
        _subscriptions = subscriptions;
        _accessEvaluator = accessEvaluator;
        _billing = billing.Value;
        _logger = logger;
        _time = time ?? TimeProvider.System;
    }

    public async Task<MerchantDataExportResult> ExportAsync(
        Guid storeId,
        MerchantDataExportFormat format,
        CancellationToken cancellationToken = default)
    {
        if (storeId == Guid.Empty)
            throw new MerchantDataExportDeniedException("Store context required.");

        await EnsureCanExportAsync(storeId, cancellationToken).ConfigureAwait(false);

        var now = _time.GetUtcNow().UtcDateTime;
        var document = await _repository.BuildAsync(storeId, now, cancellationToken).ConfigureAwait(false);
        if (document is null || document.StoreId != storeId)
            throw new MerchantDataExportDeniedException("Store not found.");

        if (document.Store.Id != storeId)
            throw new MerchantDataExportDeniedException("Store scope mismatch.");

        _logger.LogInformation(
            "Merchant data export built. StoreId={StoreId} Format={Format} Catalog={CatalogCount} Customers={CustomerCount} Orders={OrderCount} Sales={SaleCount} Staff={StaffCount}",
            storeId,
            format,
            document.Catalog.Count,
            document.Customers.Count,
            document.Orders.Count,
            document.Sales.Count,
            document.Staff.Count);

        return format switch
        {
            MerchantDataExportFormat.Csv => new MerchantDataExportResult
            {
                Content = Encoding.UTF8.GetBytes(ToCsv(document)),
                ContentType = "text/csv; charset=utf-8",
                FileName = $"arggonstores-export-{storeId:N}-{now:yyyyMMddHHmmss}.csv",
                Document = document,
            },
            _ => new MerchantDataExportResult
            {
                Content = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions),
                ContentType = "application/json; charset=utf-8",
                FileName = $"arggonstores-export-{storeId:N}-{now:yyyyMMddHHmmss}.json",
                Document = document,
            },
        };
    }

    private async Task EnsureCanExportAsync(Guid storeId, CancellationToken cancellationToken)
    {
        // Match design-973 slice-2: when the billing flag is off the gate is a no-op.
        if (!_billing.SubscriptionsEnabled)
            return;

        var sub = await _subscriptions.GetByStoreIdAsync(storeId, cancellationToken).ConfigureAwait(false);
        if (sub is null)
            throw new MerchantDataExportDeniedException("Export unavailable: no subscription for store.");

        var caps = _accessEvaluator.Evaluate(StoreSubscriptionView.From(sub), _time.GetUtcNow().UtcDateTime);
        if (!caps.CanExport)
            throw new MerchantDataExportDeniedException("Export not permitted for this account state.");
    }

    internal static string ToCsv(MerchantDataExportDocument doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# meta");
        sb.AppendLine(string.Join(',', "exportedAtUtc", "storeId", "formatVersion"));
        sb.AppendLine(string.Join(',',
            CsvFormulaGuard.Cell(doc.ExportedAtUtc.ToString("O")),
            CsvFormulaGuard.Cell(doc.StoreId.ToString()),
            CsvFormulaGuard.Cell(doc.FormatVersion)));

        sb.AppendLine("# store");
        sb.AppendLine(string.Join(',', "id", "name", "address", "phone", "email", "hours", "subdomain", "cuit", "legalName", "ivaCondition", "grossIncomeNumber", "activityStartDate", "isActive", "createdAt", "updatedAt"));
        var s = doc.Store;
        sb.AppendLine(string.Join(',',
            CsvFormulaGuard.Cell(s.Id.ToString()),
            CsvFormulaGuard.Cell(s.Name),
            CsvFormulaGuard.Cell(s.Address),
            CsvFormulaGuard.Cell(s.Phone),
            CsvFormulaGuard.Cell(s.Email),
            CsvFormulaGuard.Cell(s.Hours),
            CsvFormulaGuard.Cell(s.Subdomain),
            CsvFormulaGuard.Cell(s.Cuit),
            CsvFormulaGuard.Cell(s.LegalName),
            CsvFormulaGuard.Cell(s.IvaCondition),
            CsvFormulaGuard.Cell(s.GrossIncomeNumber),
            CsvFormulaGuard.Cell(s.ActivityStartDate?.ToString("yyyy-MM-dd")),
            CsvFormulaGuard.Cell(s.IsActive ? "true" : "false"),
            CsvFormulaGuard.Cell(s.CreatedAt.ToString("O")),
            CsvFormulaGuard.Cell(s.UpdatedAt.ToString("O"))));

        sb.AppendLine("# config");
        sb.AppendLine(string.Join(',', "requireIndependentApprover", "deliveryEnabled", "timezone", "mercadoPagoEnabled", "mercadoPagoConfigured", "mercadoPagoMode", "mercadoPagoSellerEmail", "mercadoPagoAuthorizedAt", "createdAt", "updatedAt"));
        var c = doc.Config;
        sb.AppendLine(string.Join(',',
            CsvFormulaGuard.Cell(c.RequireIndependentApprover ? "true" : "false"),
            CsvFormulaGuard.Cell(c.DeliveryEnabled ? "true" : "false"),
            CsvFormulaGuard.Cell(c.Timezone),
            CsvFormulaGuard.Cell(c.MercadoPagoEnabled?.ToString()),
            CsvFormulaGuard.Cell(c.MercadoPagoConfigured ? "true" : "false"),
            CsvFormulaGuard.Cell(c.MercadoPagoMode),
            CsvFormulaGuard.Cell(c.MercadoPagoSellerEmail),
            CsvFormulaGuard.Cell(c.MercadoPagoAuthorizedAt?.ToString("O")),
            CsvFormulaGuard.Cell(c.CreatedAt.ToString("O")),
            CsvFormulaGuard.Cell(c.UpdatedAt.ToString("O"))));

        sb.AppendLine("# catalog");
        sb.AppendLine(string.Join(',', "productId", "barcode", "name", "description", "unitType", "taxRate", "categoryId", "categoryName", "productIsActive", "linkedIsActive", "price", "stock", "minStock"));
        foreach (var row in doc.Catalog)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.ProductId.ToString()),
                CsvFormulaGuard.Cell(row.Barcode),
                CsvFormulaGuard.Cell(row.Name),
                CsvFormulaGuard.Cell(row.Description),
                CsvFormulaGuard.Cell(row.UnitType),
                CsvFormulaGuard.Cell(row.TaxRate.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.CategoryId?.ToString()),
                CsvFormulaGuard.Cell(row.CategoryName),
                CsvFormulaGuard.Cell(row.ProductIsActive ? "true" : "false"),
                CsvFormulaGuard.Cell(row.LinkedIsActive ? "true" : "false"),
                CsvFormulaGuard.Cell(row.Price?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Stock?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.MinStock?.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }

        sb.AppendLine("# customers");
        sb.AppendLine(string.Join(',', "id", "fullName", "documentNumber", "email", "phone", "notes", "createdAt", "updatedAt"));
        foreach (var row in doc.Customers)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.FullName),
                CsvFormulaGuard.Cell(row.DocumentNumber),
                CsvFormulaGuard.Cell(row.Email),
                CsvFormulaGuard.Cell(row.Phone),
                CsvFormulaGuard.Cell(row.Notes),
                CsvFormulaGuard.Cell(row.CreatedAt.ToString("O")),
                CsvFormulaGuard.Cell(row.UpdatedAt.ToString("O"))));
        }

        sb.AppendLine("# orders");
        sb.AppendLine(string.Join(',', "id", "customerName", "customerEmail", "customerPhone", "fulfillmentMethod", "paymentMethod", "shippingAddressLine1", "shippingAddressLine2", "city", "stateOrProvince", "postalCode", "notes", "subTotal", "taxTotal", "total", "status", "paymentStatus", "createdAt", "paidAt"));
        foreach (var row in doc.Orders)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.CustomerName),
                CsvFormulaGuard.Cell(row.CustomerEmail),
                CsvFormulaGuard.Cell(row.CustomerPhone),
                CsvFormulaGuard.Cell(row.FulfillmentMethod),
                CsvFormulaGuard.Cell(row.PaymentMethod),
                CsvFormulaGuard.Cell(row.ShippingAddressLine1),
                CsvFormulaGuard.Cell(row.ShippingAddressLine2),
                CsvFormulaGuard.Cell(row.City),
                CsvFormulaGuard.Cell(row.StateOrProvince),
                CsvFormulaGuard.Cell(row.PostalCode),
                CsvFormulaGuard.Cell(row.Notes),
                CsvFormulaGuard.Cell(row.SubTotal.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.TaxTotal.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Total.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Status),
                CsvFormulaGuard.Cell(row.PaymentStatus),
                CsvFormulaGuard.Cell(row.CreatedAt.ToString("O")),
                CsvFormulaGuard.Cell(row.PaidAt?.ToString("O"))));
        }

        sb.AppendLine("# sales");
        sb.AppendLine(string.Join(',', "id", "receiptNumber", "cashierName", "subTotal", "taxTotal", "total", "status", "paymentMethod", "source", "customerName", "customerDocument", "createdAt"));
        foreach (var row in doc.Sales)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.ReceiptNumber),
                CsvFormulaGuard.Cell(row.CashierName),
                CsvFormulaGuard.Cell(row.SubTotal.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.TaxTotal.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Total.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Status),
                CsvFormulaGuard.Cell(row.PaymentMethod),
                CsvFormulaGuard.Cell(row.Source),
                CsvFormulaGuard.Cell(row.CustomerName),
                CsvFormulaGuard.Cell(row.CustomerDocument),
                CsvFormulaGuard.Cell(row.CreatedAt.ToString("O"))));
        }

        sb.AppendLine("# staff");
        sb.AppendLine(string.Join(',', "id", "username", "fullName", "role", "isActive", "createdAt"));
        foreach (var row in doc.Staff)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.Username),
                CsvFormulaGuard.Cell(row.FullName),
                CsvFormulaGuard.Cell(row.Role),
                CsvFormulaGuard.Cell(row.IsActive ? "true" : "false"),
                CsvFormulaGuard.Cell(row.CreatedAt.ToString("O"))));
        }

        if (doc.Subscription is { } sub)
        {
            sb.AppendLine("# subscription");
            sb.AppendLine(string.Join(',', "status", "accessMode", "cancelReason", "trialStartedAt", "trialEndsAt", "suspendedSince", "cancelledAt", "readOnlySince"));
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(sub.Status),
                CsvFormulaGuard.Cell(sub.AccessMode),
                CsvFormulaGuard.Cell(sub.CancelReason),
                CsvFormulaGuard.Cell(sub.TrialStartedAt.ToString("O")),
                CsvFormulaGuard.Cell(sub.TrialEndsAt.ToString("O")),
                CsvFormulaGuard.Cell(sub.SuspendedSince?.ToString("O")),
                CsvFormulaGuard.Cell(sub.CancelledAt?.ToString("O")),
                CsvFormulaGuard.Cell(sub.ReadOnlySince?.ToString("O"))));
        }

        return sb.ToString();
    }
}
