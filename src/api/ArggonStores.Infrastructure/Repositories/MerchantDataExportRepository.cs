using ArggonStores.Application.Export;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Export;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class MerchantDataExportRepository : IMerchantDataExportRepository
{
    private readonly PosDbContext _db;
    private readonly IOptions<MerchantDataExportOptions> _options;

    public MerchantDataExportRepository(PosDbContext db, IOptions<MerchantDataExportOptions> options)
    {
        _db = db;
        _options = options;
    }

    public async Task<MerchantDataExportDocument?> BuildAsync(
        Guid storeId,
        DateTime exportedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        var max = Math.Max(1, opts.MaxRowsPerSection);
        var timeoutSeconds = Math.Max(1, opts.CommandTimeoutSeconds);
        _db.Database.SetCommandTimeout(TimeSpan.FromSeconds(timeoutSeconds));

        var sections = new List<MerchantDataExportSectionInfo>();

        var store = await _db.Stores.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken)
            .ConfigureAwait(false);
        if (store is null)
            return null;

        var settings = await _db.StoreSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StoreId == storeId, cancellationToken)
            .ConfigureAwait(false);

        var catalogRaw = await (
            from sp in _db.StoreProducts.AsNoTracking()
            where sp.StoreId == storeId
            join p in _db.Products.AsNoTracking() on sp.ProductId equals p.Id
            join c in _db.Categories.AsNoTracking() on p.CategoryId equals c.Id into cj
            from c in cj.DefaultIfEmpty()
            join price in _db.StoreProductPrices.AsNoTracking()
                on new { sp.StoreId, sp.ProductId } equals new { price.StoreId, price.ProductId } into pj
            from price in pj.DefaultIfEmpty()
            join inv in _db.StoreInventories.AsNoTracking()
                on new { sp.StoreId, sp.ProductId } equals new { inv.StoreId, inv.ProductId } into ij
            from inv in ij.DefaultIfEmpty()
            orderby p.Name
            select new MerchantCatalogExportRow
            {
                ProductId = p.Id,
                Barcode = p.Barcode,
                Name = p.Name,
                Description = p.Description,
                UnitType = p.UnitType.ToString(),
                TaxRate = p.TaxRate,
                CategoryId = p.CategoryId,
                CategoryName = c != null ? c.Name : null,
                ProductIsActive = p.IsActive,
                LinkedIsActive = sp.IsActive,
                Price = price != null ? price.Price : null,
                Stock = inv != null ? inv.Stock : null,
                MinStock = inv != null ? inv.MinStock : null,
            })
            .Take(max + 1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var (catalog, catalogTruncated) = MerchantDataExportCaps.TakeSection(catalogRaw, max);
        sections.Add(Info("catalog", catalog.Count, catalogTruncated));

        var customersRaw = await _db.StoreCustomers.AsNoTracking()
            .Where(c => c.StoreId == storeId)
            .OrderBy(c => c.FullName)
            .Take(max + 1)
            .Select(c => new MerchantCustomerExportRow
            {
                Id = c.Id,
                FullName = c.FullName,
                DocumentNumber = c.DocumentNumber,
                Email = c.Email,
                Phone = c.Phone,
                Notes = c.Notes,
                CreatedAt = c.CreatedAt,
                UpdatedAt = c.UpdatedAt,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var (customers, customersTruncated) = MerchantDataExportCaps.TakeSection(customersRaw, max);
        sections.Add(Info("customers", customers.Count, customersTruncated));

        // OrderToken deliberately omitted (capability secret).
        var ordersRaw = await _db.EcommerceOrders.AsNoTracking()
            .Where(o => o.StoreId == storeId)
            .OrderByDescending(o => o.CreatedAt)
            .Take(max + 1)
            .Select(o => new MerchantOrderExportRow
            {
                Id = o.Id,
                CustomerName = o.CustomerName,
                CustomerEmail = o.CustomerEmail,
                CustomerPhone = o.CustomerPhone,
                FulfillmentMethod = o.FulfillmentMethod.ToString(),
                PaymentMethod = o.PaymentMethod.ToString(),
                ShippingAddressLine1 = o.ShippingAddressLine1,
                ShippingAddressLine2 = o.ShippingAddressLine2,
                City = o.City,
                StateOrProvince = o.StateOrProvince,
                PostalCode = o.PostalCode,
                Notes = o.Notes,
                SubTotal = o.SubTotal,
                TaxTotal = o.TaxTotal,
                Total = o.Total,
                Status = o.Status.ToString(),
                PaymentStatus = o.PaymentStatus.ToString(),
                CreatedAt = o.CreatedAt,
                PaidAt = o.PaidAt,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var (orders, ordersTruncated) = MerchantDataExportCaps.TakeSection(ordersRaw, max);
        sections.Add(Info("orders", orders.Count, ordersTruncated));

        // Order items: subquery against the same capped orders set (no materialised IN).
        List<MerchantOrderItemExportRow> orderItems = [];
        var orderItemsTruncated = false;
        if (orders.Count > 0)
        {
            var cappedOrderIds = CappedOrderIdsQuery(storeId, max);
            var orderItemsRaw = await (
                from item in _db.EcommerceOrderItems.AsNoTracking()
                join o in _db.EcommerceOrders.AsNoTracking() on item.EcommerceOrderId equals o.Id
                where cappedOrderIds.Contains(item.EcommerceOrderId)
                orderby o.CreatedAt descending, item.Id
                select new MerchantOrderItemExportRow
                {
                    Id = item.Id,
                    OrderId = item.EcommerceOrderId,
                    ProductId = item.ProductId,
                    ProductName = item.ProductName,
                    Barcode = item.Barcode,
                    UnitPrice = item.UnitPrice,
                    Quantity = item.Quantity,
                    TaxRate = item.TaxRate,
                    LineSubTotal = item.LineSubTotal,
                    LineTaxTotal = item.LineTaxTotal,
                    LineTotal = item.LineTotal,
                })
                .Take(max + 1)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            (orderItems, orderItemsTruncated) = MerchantDataExportCaps.CapChildrenAtParentBoundary(
                orderItemsRaw, i => i.OrderId, max);
        }
        sections.Add(Info("orderItems", orderItems.Count, orderItemsTruncated));

        var salesRaw = await _db.Sales.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .OrderByDescending(s => s.CreatedAt)
            .Take(max + 1)
            .Select(s => new MerchantSaleExportRow
            {
                Id = s.Id,
                ReceiptNumber = s.ReceiptNumber,
                CashierName = s.CashierName,
                SubTotal = s.SubTotal,
                TaxTotal = s.TaxTotal,
                Total = s.Total,
                Status = s.Status.ToString(),
                PaymentMethod = s.PaymentMethod.ToString(),
                Source = s.Source,
                CustomerName = s.CustomerName,
                CustomerDocument = s.CustomerDocument,
                CreatedAt = s.CreatedAt,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var (sales, salesTruncated) = MerchantDataExportCaps.TakeSection(salesRaw, max);
        sections.Add(Info("sales", sales.Count, salesTruncated));

        // Sale items: subquery against capped sales.
        List<MerchantSaleItemExportRow> saleItems = [];
        var saleItemsTruncated = false;
        if (sales.Count > 0)
        {
            var cappedSaleIds = CappedSaleIdsQuery(storeId, max);
            var saleItemsRaw = await (
                from item in _db.SaleItems.AsNoTracking()
                join s in _db.Sales.AsNoTracking() on item.SaleId equals s.Id
                where cappedSaleIds.Contains(item.SaleId)
                orderby s.CreatedAt descending, item.Id
                select new MerchantSaleItemExportRow
                {
                    Id = item.Id,
                    SaleId = item.SaleId,
                    ProductId = item.ProductId,
                    ProductName = item.ProductName,
                    Barcode = item.Barcode,
                    UnitPrice = item.UnitPrice,
                    Quantity = item.Quantity,
                    TaxRate = item.TaxRate,
                    LineTotal = item.LineTotal,
                    Weight = item.Weight,
                })
                .Take(max + 1)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            (saleItems, saleItemsTruncated) = MerchantDataExportCaps.CapChildrenAtParentBoundary(
                saleItemsRaw, i => i.SaleId, max);
        }
        sections.Add(Info("saleItems", saleItems.Count, saleItemsTruncated));

        // Payment transactions: business fields only; subquery on capped orders.
        List<MerchantPaymentTransactionExportRow> paymentTransactions = [];
        var paymentTxTruncated = false;
        if (orders.Count > 0)
        {
            var cappedOrderIds = CappedOrderIdsQuery(storeId, max);
            var paymentRaw = await (
                from t in _db.PaymentTransactions.AsNoTracking()
                join o in _db.EcommerceOrders.AsNoTracking() on t.EcommerceOrderId equals o.Id
                where t.StoreId == storeId && cappedOrderIds.Contains(t.EcommerceOrderId)
                orderby o.CreatedAt descending, t.CreatedAt descending, t.Id
                select new MerchantPaymentTransactionExportRow
                {
                    Id = t.Id,
                    OrderId = t.EcommerceOrderId,
                    SaleId = null,
                    CreatedAt = t.CreatedAt,
                    CompletedAt = t.CompletedAt,
                    Amount = t.Amount,
                    Currency = "ARS",
                    Method = t.Provider,
                    Status = t.Status.ToString(),
                    ProviderOperationId = t.ProviderPaymentId ?? t.ProviderReference,
                    RefundedAmount = t.RefundedAmount,
                    ProviderStatus = t.ProviderStatus,
                })
                .Take(max + 1)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            (paymentTransactions, paymentTxTruncated) = MerchantDataExportCaps.CapChildrenAtParentBoundary(
                paymentRaw, t => t.OrderId ?? Guid.Empty, max);
        }
        sections.Add(Info("paymentTransactions", paymentTransactions.Count, paymentTxTruncated));

        // PasswordHash never projected.
        var staffRaw = await _db.Users.AsNoTracking()
            .Where(u => u.StoreId == storeId)
            .OrderBy(u => u.Username)
            .Take(max + 1)
            .Select(u => new MerchantStaffExportRow
            {
                Id = u.Id,
                Username = u.Username,
                FullName = u.FullName,
                Role = u.Role.ToString(),
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var (staff, staffTruncated) = MerchantDataExportCaps.TakeSection(staffRaw, max);
        sections.Add(Info("staff", staff.Count, staffTruncated));

        // Stock movements: StoreId column (nullable) — SQL = excludes NULL.
        var stockRaw = await _db.StockMovements.AsNoTracking()
            .Where(m => m.StoreId == storeId)
            .OrderByDescending(m => m.CreatedAt)
            .Take(max + 1)
            .Select(m => new MerchantStockMovementExportRow
            {
                Id = m.Id,
                ProductId = m.ProductId,
                Quantity = m.Quantity,
                Type = m.Type.ToString(),
                Reason = m.Reason.ToString(),
                UserId = m.UserId,
                Notes = m.Notes,
                EcommerceOrderId = m.EcommerceOrderId,
                CreatedAt = m.CreatedAt,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var (stockMovements, stockTruncated) = MerchantDataExportCaps.TakeSection(stockRaw, max);
        sections.Add(Info("stockMovements", stockMovements.Count, stockTruncated));

        var cashShiftsRaw = await _db.CashShifts.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .OrderByDescending(s => s.OpenedAt)
            .Take(max + 1)
            .Select(s => new MerchantCashShiftExportRow
            {
                Id = s.Id,
                CashierId = s.CashierId,
                OpenedAt = s.OpenedAt,
                ClosedAt = s.ClosedAt,
                OpeningBalance = s.OpeningBalance,
                ClosingBalance = s.ClosingBalance,
                ExpectedBalance = s.ExpectedBalance,
                Difference = s.Difference,
                Status = s.Status.ToString(),
                ReconciliationStatus = s.ReconciliationStatus.ToString(),
                ApprovedByUserId = s.ApprovedByUserId,
                ApprovedAt = s.ApprovedAt,
                AdjustedByUserId = s.AdjustedByUserId,
                AdjustedAt = s.AdjustedAt,
                AdjustmentNote = s.AdjustmentNote,
                Notes = s.Notes,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var (cashShifts, cashShiftsTruncated) = MerchantDataExportCaps.TakeSection(cashShiftsRaw, max);
        sections.Add(Info("cashShifts", cashShifts.Count, cashShiftsTruncated));

        // Cash transactions: subquery on capped shifts (no materialised IN list).
        List<MerchantCashTransactionExportRow> cashTxFlat = [];
        var cashTxTruncated = false;
        if (cashShifts.Count > 0)
        {
            var cappedShiftIds = CappedShiftIdsQuery(storeId, max);
            var txRaw = await (
                from t in _db.CashTransactions.AsNoTracking()
                join s in _db.CashShifts.AsNoTracking() on t.CashShiftId equals s.Id
                where cappedShiftIds.Contains(t.CashShiftId)
                orderby s.OpenedAt descending, t.CreatedAt descending, t.Id
                select new MerchantCashTransactionExportRow
                {
                    Id = t.Id,
                    CashShiftId = t.CashShiftId,
                    Type = t.Type.ToString(),
                    Amount = t.Amount,
                    ReferenceType = t.ReferenceType,
                    ReferenceId = t.ReferenceId,
                    Notes = t.Notes,
                    CreatedAt = t.CreatedAt,
                })
                .Take(max + 1)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            (cashTxFlat, cashTxTruncated) = MerchantDataExportCaps.CapChildrenAtParentBoundary(
                txRaw, t => t.CashShiftId, max);

            var byShift = cashTxFlat.GroupBy(t => t.CashShiftId)
                .ToDictionary(g => g.Key, g => g.ToList());
            cashShifts = cashShifts
                .Select(s => new MerchantCashShiftExportRow
                {
                    Id = s.Id,
                    CashierId = s.CashierId,
                    OpenedAt = s.OpenedAt,
                    ClosedAt = s.ClosedAt,
                    OpeningBalance = s.OpeningBalance,
                    ClosingBalance = s.ClosingBalance,
                    ExpectedBalance = s.ExpectedBalance,
                    Difference = s.Difference,
                    Status = s.Status,
                    ReconciliationStatus = s.ReconciliationStatus,
                    ApprovedByUserId = s.ApprovedByUserId,
                    ApprovedAt = s.ApprovedAt,
                    AdjustedByUserId = s.AdjustedByUserId,
                    AdjustedAt = s.AdjustedAt,
                    AdjustmentNote = s.AdjustmentNote,
                    Notes = s.Notes,
                    Transactions = byShift.TryGetValue(s.Id, out var txs) ? txs : [],
                })
                .ToList();
        }
        sections.Add(Info("cashTransactions", cashTxFlat.Count, cashTxTruncated));

        var subscription = await _db.StoreSubscriptions.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .Select(s => new MerchantSubscriptionExportRow
            {
                Status = s.Status.ToString(),
                AccessMode = s.AccessMode.HasValue ? s.AccessMode.Value.ToString() : null,
                CancelReason = s.CancelReason,
                TrialStartedAt = s.TrialStartedAt,
                TrialEndsAt = s.TrialEndsAt,
                SuspendedSince = s.SuspendedSince,
                CancelledAt = s.CancelledAt,
                ReadOnlySince = s.ReadOnlySince,
            })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return new MerchantDataExportDocument
        {
            ExportedAtUtc = exportedAtUtc,
            StoreId = storeId,
            FormatVersion = "4",
            Sections = sections,
            Store = new MerchantStoreExportRow
            {
                Id = store.Id,
                Name = store.Name,
                Address = store.Address,
                Phone = store.Phone,
                Email = store.Email,
                Hours = store.Hours,
                Subdomain = store.Subdomain,
                Cuit = store.Cuit,
                LegalName = store.LegalName,
                IvaCondition = store.IvaCondition?.ToString(),
                GrossIncomeNumber = store.GrossIncomeNumber,
                ActivityStartDate = store.ActivityStartDate,
                ReceptorConditionKey = store.ReceptorConditionKey,
                ReceptorCondicionIvaId = store.ReceptorCondicionIvaId,
                ReceptorDocTipo = store.ReceptorDocTipo,
                ReceptorDocNro = store.ReceptorDocNro,
                ReceptorName = store.ReceptorName,
                ReceptorProfileVersion = store.ReceptorProfileVersion,
                ReceptorUpdatedAt = store.ReceptorUpdatedAt,
                IsActive = store.IsActive,
                CreatedAt = store.CreatedAt,
                UpdatedAt = store.UpdatedAt,
            },
            Config = settings is null
                ? new MerchantStoreConfigExportRow()
                : new MerchantStoreConfigExportRow
                {
                    RequireIndependentApprover = settings.RequireIndependentApprover,
                    DeliveryEnabled = settings.DeliveryEnabled,
                    Timezone = settings.Timezone,
                    MercadoPagoEnabled = settings.MercadoPagoEnabled,
                    // Secrets (AccessToken/RefreshToken/WebhookSecret encrypted) never exported.
                    MercadoPagoConfigured = !string.IsNullOrWhiteSpace(settings.MercadoPagoAccessTokenEncrypted)
                        || !string.IsNullOrWhiteSpace(settings.MercadoPagoRefreshTokenEncrypted),
                    MercadoPagoMode = settings.MercadoPagoMode,
                    MercadoPagoSellerEmail = settings.MercadoPagoSellerEmail,
                    MercadoPagoAuthorizedAt = settings.MercadoPagoAuthorizedAt,
                    CreatedAt = settings.CreatedAt,
                    UpdatedAt = settings.UpdatedAt,
                },
            Catalog = catalog,
            Customers = customers,
            Orders = orders,
            OrderItems = orderItems,
            Sales = sales,
            SaleItems = saleItems,
            PaymentTransactions = paymentTransactions,
            StockMovements = stockMovements,
            CashShifts = cashShifts,
            Staff = staff,
            Subscription = subscription,
        };
    }

    private IQueryable<Guid> CappedOrderIdsQuery(Guid storeId, int max) =>
        _db.EcommerceOrders.AsNoTracking()
            .Where(o => o.StoreId == storeId)
            .OrderByDescending(o => o.CreatedAt)
            .Take(max)
            .Select(o => o.Id);

    private IQueryable<Guid> CappedSaleIdsQuery(Guid storeId, int max) =>
        _db.Sales.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .OrderByDescending(s => s.CreatedAt)
            .Take(max)
            .Select(s => s.Id);

    private IQueryable<Guid> CappedShiftIdsQuery(Guid storeId, int max) =>
        _db.CashShifts.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .OrderByDescending(s => s.OpenedAt)
            .Take(max)
            .Select(s => s.Id);

    private static MerchantDataExportSectionInfo Info(string name, int rowCount, bool truncated) =>
        new() { Name = name, RowCount = rowCount, Truncated = truncated };
}
