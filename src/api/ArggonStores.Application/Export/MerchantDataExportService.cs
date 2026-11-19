using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Retention;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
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
    private readonly IMerchantDataExportConcurrencyGate _concurrency;
    private readonly MerchantDataExportOptions _exportOptions;
    private readonly IOperationalPurgeRepository _purge;
    private readonly IOptions<RetentionOptions> _retention;
    private readonly ILogger<MerchantDataExportService> _logger;

    public MerchantDataExportService(
        IMerchantDataExportRepository repository,
        IStoreSubscriptionRepository subscriptions,
        IStoreAccessEvaluator accessEvaluator,
        IOptions<BillingOptions> billing,
        IOptions<MerchantDataExportOptions> exportOptions,
        IMerchantDataExportConcurrencyGate concurrency,
        IOperationalPurgeRepository purge,
        IOptions<RetentionOptions> retention,
        ILogger<MerchantDataExportService> logger,
        TimeProvider? time = null)
    {
        _repository = repository;
        _subscriptions = subscriptions;
        _accessEvaluator = accessEvaluator;
        _billing = billing.Value;
        _exportOptions = exportOptions.Value;
        _concurrency = concurrency;
        _purge = purge;
        _retention = retention;
        _logger = logger;
        _time = time ?? TimeProvider.System;
    }

    public async Task<MerchantDataExportResult> ExportAsync(
        Guid storeId,
        MerchantDataExportFormat format,
        string actorOid,
        CancellationToken cancellationToken = default)
    {
        if (storeId == Guid.Empty)
            throw new MerchantDataExportDeniedException("Store context required.");

        if (!_concurrency.TryEnter(out var lease) || lease is null)
            throw new MerchantDataExportBusyException(_exportOptions.ConcurrencyRetryAfterSeconds);

        try
        {
            await EnsureCanExportAsync(storeId, cancellationToken).ConfigureAwait(false);

            var now = _time.GetUtcNow().UtcDateTime;
            var document = await _repository.BuildAsync(storeId, now, cancellationToken).ConfigureAwait(false);
            if (document is null || document.StoreId != storeId)
                throw new MerchantDataExportDeniedException("Store not found.");

            if (document.Store.Id != storeId)
                throw new MerchantDataExportDeniedException("Store scope mismatch.");

            _logger.LogInformation(
                "Merchant data export built. StoreId={StoreId} Format={Format} Catalog={CatalogCount} Customers={CustomerCount} Orders={OrderCount} OrderItems={OrderItemCount} Sales={SaleCount} SaleItems={SaleItemCount} PaymentTransactions={PaymentTxCount} StockMovements={StockMovementCount} CashShifts={CashShiftCount} Staff={StaffCount}",
                storeId,
                format,
                document.Catalog.Count,
                document.Customers.Count,
                document.Orders.Count,
                document.OrderItems.Count,
                document.Sales.Count,
                document.SaleItems.Count,
                document.PaymentTransactions.Count,
                document.StockMovements.Count,
                document.CashShifts.Count,
                document.Staff.Count);

            // Legal Q7 / design-1003 §13: set ExportCompletedAt from the #1023 export hook (#1143 DEFINER).
            await MarkExportCompletedForPurgeAsync(storeId, now, actorOid, cancellationToken).ConfigureAwait(false);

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
        finally
        {
            lease.Dispose();
        }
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


    /// <summary>
    /// #1003b / Legal Q7: prefer export API hook over Manager ack. Creates a pending
    /// purge-state row when the store is Suspended/Cancelled with SuspendedSince.
    /// Re-arms when <c>SuspendedAt</c> does not match the current episode so a prior
    /// export cannot unlock purge after reactivate → resuspend (Reviewer M2 on #1140).
    /// </summary>
    private async Task MarkExportCompletedForPurgeAsync(
        Guid storeId,
        DateTime nowUtc,
        string actorOid,
        CancellationToken cancellationToken)
    {
        // Episode-scoped: only Suspended/Cancelled with SuspendedSince (design-1003 Q7).
        // Active/Trial exports must not create a purge-state row or unlock the purge gate.
        var sub = await _subscriptions.GetByStoreIdAsync(storeId, cancellationToken).ConfigureAwait(false);
        if (sub?.SuspendedSince is not { } suspendedSince)
            return;
        if (sub.Status is not (SubscriptionStatus.Suspended or SubscriptionStatus.Cancelled))
            return;

        var oid = (actorOid ?? string.Empty).Trim();
        if (oid.Length == 0)
        {
            _logger.LogWarning(
                "ExportCompletedAt skipped: missing actor oid. StoreId={StoreId}",
                storeId);
            return;
        }

        var days = Math.Max(1, _retention.Value.OperationalPurgeDaysAfterSuspend);
        var eligibleAt = suspendedSince.AddDays(days);

        // #1143: DEFINER setter (create/re-arm/first-write + PlatformAudits). ActorTid is staff (Manager JWT).
        // Best-effort (Security / M57 / #1292): a marker failure, including 42501 after the
        // api login loses EXECUTE, must not fail the export. The purge treats a missing
        // marker as not exported.
        try
        {
            var result = await _purge.MarkExportCompletedAsync(
                storeId,
                suspendedSince,
                eligibleAt,
                oid,
                actorTid: "staff",
                correlationId: Guid.NewGuid(),
                cancellationToken).ConfigureAwait(false);

            if (result.WasSet)
            {
                _logger.LogInformation(
                    "ExportCompletedAt recorded for operational purge gate. StoreId={StoreId} Rearmed={Rearmed} AuditId={AuditId}",
                    storeId,
                    result.Rearmed,
                    result.AuditId);
            }
            else
            {
                _logger.LogInformation(
                    "ExportCompletedAt already set for current episode (first-write wins). StoreId={StoreId} ExportCompletedAt={ExportCompletedAt}",
                    storeId,
                    result.ExportCompletedAt);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                "Export completion mark failed. StoreId={StoreId} SqlState={SqlState}",
                storeId,
                ExportMarkMetrics.GetSqlState(ex));
            ExportMarkMetrics.RecordFailure();
        }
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

        sb.AppendLine("# sections");
        sb.AppendLine(string.Join(',', "name", "rowCount", "truncated"));
        foreach (var section in doc.Sections)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(section.Name),
                CsvFormulaGuard.Cell(section.RowCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(section.Truncated ? "true" : "false")));
        }

        sb.AppendLine("# store");
        sb.AppendLine(string.Join(',', "id", "name", "address", "phone", "email", "hours", "subdomain", "cuit", "legalName", "ivaCondition", "grossIncomeNumber", "activityStartDate", "receptorConditionKey", "receptorCondicionIvaId", "receptorDocTipo", "receptorDocNro", "receptorName", "receptorProfileVersion", "receptorUpdatedAt", "isActive", "createdAt", "updatedAt"));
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
            CsvFormulaGuard.Cell(s.ReceptorConditionKey),
            CsvFormulaGuard.Cell(s.ReceptorCondicionIvaId?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            CsvFormulaGuard.Cell(s.ReceptorDocTipo?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            CsvFormulaGuard.Cell(s.ReceptorDocNro),
            CsvFormulaGuard.Cell(s.ReceptorName),
            CsvFormulaGuard.Cell(s.ReceptorProfileVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            CsvFormulaGuard.Cell(s.ReceptorUpdatedAt?.ToString("O")),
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

        sb.AppendLine("# orderItems");
        sb.AppendLine(string.Join(',', "id", "orderId", "productId", "productName", "barcode", "unitPrice", "quantity", "taxRate", "lineSubTotal", "lineTaxTotal", "lineTotal"));
        foreach (var row in doc.OrderItems)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.OrderId.ToString()),
                CsvFormulaGuard.Cell(row.ProductId.ToString()),
                CsvFormulaGuard.Cell(row.ProductName),
                CsvFormulaGuard.Cell(row.Barcode),
                CsvFormulaGuard.Cell(row.UnitPrice.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.TaxRate.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.LineSubTotal.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.LineTaxTotal.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.LineTotal.ToString(System.Globalization.CultureInfo.InvariantCulture))));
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


        sb.AppendLine("# saleItems");
        sb.AppendLine(string.Join(',', "id", "saleId", "productId", "productName", "barcode", "unitPrice", "quantity", "taxRate", "lineTotal", "weight"));
        foreach (var row in doc.SaleItems)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.SaleId.ToString()),
                CsvFormulaGuard.Cell(row.ProductId.ToString()),
                CsvFormulaGuard.Cell(row.ProductName),
                CsvFormulaGuard.Cell(row.Barcode),
                CsvFormulaGuard.Cell(row.UnitPrice.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.TaxRate.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.LineTotal.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Weight?.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }

        sb.AppendLine("# paymentTransactions");
        sb.AppendLine(string.Join(',', "id", "orderId", "saleId", "createdAt", "completedAt", "amount", "currency", "method", "status", "providerOperationId", "refundedAmount", "providerStatus"));
        foreach (var row in doc.PaymentTransactions)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.OrderId?.ToString()),
                CsvFormulaGuard.Cell(row.SaleId?.ToString()),
                CsvFormulaGuard.Cell(row.CreatedAt.ToString("O")),
                CsvFormulaGuard.Cell(row.CompletedAt?.ToString("O")),
                CsvFormulaGuard.Cell(row.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Currency),
                CsvFormulaGuard.Cell(row.Method),
                CsvFormulaGuard.Cell(row.Status),
                CsvFormulaGuard.Cell(row.ProviderOperationId),
                CsvFormulaGuard.Cell(row.RefundedAmount?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.ProviderStatus)));
        }

        sb.AppendLine("# stockMovements");
        sb.AppendLine(string.Join(',', "id", "productId", "quantity", "type", "reason", "userId", "notes", "ecommerceOrderId", "createdAt"));
        foreach (var row in doc.StockMovements)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.ProductId.ToString()),
                CsvFormulaGuard.Cell(row.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Type),
                CsvFormulaGuard.Cell(row.Reason),
                CsvFormulaGuard.Cell(row.UserId?.ToString()),
                CsvFormulaGuard.Cell(row.Notes),
                CsvFormulaGuard.Cell(row.EcommerceOrderId?.ToString()),
                CsvFormulaGuard.Cell(row.CreatedAt.ToString("O"))));
        }

        sb.AppendLine("# cashShifts");
        sb.AppendLine(string.Join(',', "id", "cashierId", "openedAt", "closedAt", "openingBalance", "closingBalance", "expectedBalance", "difference", "status", "reconciliationStatus", "approvedByUserId", "approvedAt", "adjustedByUserId", "adjustedAt", "adjustmentNote", "notes"));
        foreach (var row in doc.CashShifts)
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.CashierId.ToString()),
                CsvFormulaGuard.Cell(row.OpenedAt.ToString("O")),
                CsvFormulaGuard.Cell(row.ClosedAt?.ToString("O")),
                CsvFormulaGuard.Cell(row.OpeningBalance.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.ClosingBalance?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.ExpectedBalance.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Difference?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.Status),
                CsvFormulaGuard.Cell(row.ReconciliationStatus),
                CsvFormulaGuard.Cell(row.ApprovedByUserId?.ToString()),
                CsvFormulaGuard.Cell(row.ApprovedAt?.ToString("O")),
                CsvFormulaGuard.Cell(row.AdjustedByUserId?.ToString()),
                CsvFormulaGuard.Cell(row.AdjustedAt?.ToString("O")),
                CsvFormulaGuard.Cell(row.AdjustmentNote),
                CsvFormulaGuard.Cell(row.Notes)));
        }

        sb.AppendLine("# cashTransactions");
        sb.AppendLine(string.Join(',', "id", "cashShiftId", "type", "amount", "referenceType", "referenceId", "notes", "createdAt"));
        foreach (var row in doc.CashShifts.SelectMany(s => s.Transactions))
        {
            sb.AppendLine(string.Join(',',
                CsvFormulaGuard.Cell(row.Id.ToString()),
                CsvFormulaGuard.Cell(row.CashShiftId.ToString()),
                CsvFormulaGuard.Cell(row.Type),
                CsvFormulaGuard.Cell(row.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvFormulaGuard.Cell(row.ReferenceType),
                CsvFormulaGuard.Cell(row.ReferenceId?.ToString()),
                CsvFormulaGuard.Cell(row.Notes),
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
