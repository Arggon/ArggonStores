using ArggonStores.Application.Common;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Domain;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using TimeZoneConverter;

namespace ArggonStores.Application.Sales;

public class SaleService : ISaleService
{
    private readonly ISaleRepository _saleRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IStoreProductPriceResolver _priceResolver;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IUserRepository _userRepository;
    private readonly IProductRepository _productRepository;
    private readonly ICashShiftService _cashShiftService;
    private readonly IStockVersionService _stockVersionService;
    private readonly IStoreSettingsRepository _storeSettingsRepository;
    private readonly IDbExceptionInspector _dbExceptionInspector;
    private readonly ITaxPolicy _taxPolicy;
    private readonly TimeProvider _timeProvider;
    private readonly IStoreCustomerRepository? _storeCustomerRepository;

    /// <summary>
    /// Bounded retry budget for receipt-number collisions: concurrent same-store
    /// sales on disjoint products are not serialized by inventory row locks, so
    /// the COUNT-based receipt number can lose the (StoreId, ReceiptNumber)
    /// unique index. Each retry re-reads the count inside a fresh transaction.
    /// </summary>
    private const int MaxReceiptNumberingAttempts = 3;

    public SaleService(
        ISaleRepository saleRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IStockMovementRepository stockMovementRepository,
        IStoreProductPriceResolver priceResolver,
        IUnitOfWork unitOfWork,
        IUserRepository userRepository,
        IProductRepository productRepository,
        ICashShiftService cashShiftService,
        IStockVersionService stockVersionService,
        IStoreSettingsRepository storeSettingsRepository,
        IDbExceptionInspector dbExceptionInspector,
        ITaxPolicy taxPolicy,
        TimeProvider? timeProvider = null,
        IStoreCustomerRepository? storeCustomerRepository = null)
    {
        _saleRepository = saleRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _stockMovementRepository = stockMovementRepository;
        _priceResolver = priceResolver;
        _unitOfWork = unitOfWork;
        _userRepository = userRepository;
        _productRepository = productRepository;
        _cashShiftService = cashShiftService;
        _stockVersionService = stockVersionService;
        _storeSettingsRepository = storeSettingsRepository;
        _dbExceptionInspector = dbExceptionInspector;
        _taxPolicy = taxPolicy;
        // Optional clock seam (spec-test-suite-determinism-129): production and
        // DI resolve the wall clock; tests inject a FakeTimeProvider so
        // receipt-day bucketing is deterministic across DST transitions.
        _timeProvider = timeProvider ?? TimeProvider.System;
        _storeCustomerRepository = storeCustomerRepository;
    }

    public async Task<CreateSaleResult?> CreateSaleAsync(Guid storeId, CreateSaleRequest request, Guid cashierId, CancellationToken cancellationToken = default)
    {
        var existingSale = await GetSaleByExternalIdAsync(request.ExternalId, cancellationToken);
        if (existingSale is not null)
        {
            return new CreateSaleResult(existingSale, false);
        }

        var paymentMethod = ParsePaymentMethod(request.PaymentMethod);
        var isCashPayment = paymentMethod == PaymentMethod.Cash;
        if (isCashPayment)
        {
            var hasOpenShift = await _cashShiftService.HasOpenShiftAsync(cashierId, cancellationToken);
            if (!hasOpenShift)
            {
                throw new DomainValidationException("No hay turno de caja abierto. Tenés que abrir un turno antes de cobrar en efectivo.");
            }
        }

        var customer = await ResolveCustomerAsync(storeId, request.CustomerId, cancellationToken);

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // Tax kill-switch (task-flag-disable-taxes): with Features:Taxes:Enabled
        // off, new sale lines stamp an effective rate of 0 so the domain's
        // CalculateTotals yields TaxTotal 0 — the domain entity is untouched, and
        // stored historic rows keep their snapshots. The out-of-range hard-fail
        // below still guards data integrity regardless of the flag.
        var taxesEnabled = _taxPolicy.TaxesEnabled;

        var storeSettings = storeId != Guid.Empty
            ? await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken)
            : null;
        var storeTimeZone = TryResolveTimeZone(storeSettings?.Timezone);

        var user = await _userRepository.GetByIdAsync(cashierId, cancellationToken);
        var cashierName = user?.FullName ?? "Unknown";

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _productRepository.GetByIdsAsync(productIds, cancellationToken);
        var productDict = products.ToDictionary(p => p.Id);

        var resolvedPrices = await _priceResolver.GetPricesAsync(productIds, storeId, cancellationToken);

        List<StoreInventory> inventories;
        if (storeId != Guid.Empty)
        {
            inventories = await _storeInventoryRepository.GetByStoreProductIdsAsync(storeId, productIds, cancellationToken);
        }
        else
        {
            inventories = await _storeInventoryRepository.GetStockForProductIdsAsync(productIds, cancellationToken);
        }

        foreach (var requestItem in request.Items)
        {
            if (requestItem.Quantity <= 0)
            {
                throw new DomainValidationException("Quantity must be greater than zero.");
            }

            if (!productDict.TryGetValue(requestItem.ProductId, out var product) || !product.IsActive)
            {
                throw new DomainValidationException("Product not found.");
            }

            if (product.UnitType == UnitType.Weight &&
                !CartItem.IsWithinDecimalPlaces(requestItem.Quantity, CartItem.UnitTypeWeight))
            {
                // Same shared 2-decimal rule (CartItem.MaxWeightDecimalPlaces) the client
                // steppers snap to and CartService enforces — the rule stock reception
                // already applies (task-align-weight-quantities-to-two-decimals).
                throw new DomainValidationException($"Quantity must have at most {CartItem.MaxWeightDecimalPlaces} decimal places for weight products.");
            }

            // Option A (task-saleitem-taxrate-hardfail, product-owner decision
            // 2026-10-02): a legacy row with an out-of-range stored rate would be
            // sold with garbage IVA computed into the total, and spec
            // product-tax-rate-input-141 forbids rewriting stored rows because the
            // intended value cannot be inferred. Refuse the sale before any
            // persistence and direct the manager to the inventory edit form,
            // which already blocks saving until the rate is corrected.
            EnsureSellableTaxRate(product.Name, product.TaxRate);

            decimal availableStock;
            if (storeId != Guid.Empty)
            {
                availableStock = inventories
                    .Where(si => si.StoreId == storeId && si.ProductId == product.Id)
                    .Sum(si => si.Stock);
            }
            else
            {
                availableStock = inventories
                    .Where(si => si.ProductId == product.Id)
                    .Sum(si => si.Stock);
            }

            if (availableStock < requestItem.Quantity)
            {
                // Name the product so the POS can show which line the stock
                // rejection refers to instead of a generic message
                // (bug-pos-scan-out-of-stock-silent-add).
                throw new InsufficientStockException($"Insufficient stock for product {product.Name}.");
            }

            var unitPrice = resolvedPrices.GetValueOrDefault(product.Id);
            if (unitPrice <= 0)
            {
                throw new DomainValidationException($"Product {product.Name} has no price configured for this store.");
            }
        }

        Sale? sale = null;

        try
        {
            // Receipt numbering (COUNT + 1) is only partially serialized: the
            // inventory row locks taken by TryDeductStockAtomicallyAsync order
            // sales touching the same products, but same-store sales on disjoint
            // products can still race and both compute the same receipt number.
            // The loser hits the (StoreId, ReceiptNumber) unique index at save
            // time; retry with a freshly read count inside a fresh transaction
            // (bounded attempts) before surfacing a typed conflict (HTTP 409).
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await _unitOfWork.ExecuteInTransactionAsync(async ct =>
                    {
                        var saleItems = request.Items
                            .OrderBy(i => i.ProductId)
                            .Select(requestItem =>
                            {
                                var itemProduct = productDict[requestItem.ProductId];
                                return new SaleItem(
                                    Guid.NewGuid(),
                                    itemProduct.Id,
                                    itemProduct.Name,
                                    itemProduct.Barcode,
                                    resolvedPrices.GetValueOrDefault(itemProduct.Id),
                                    requestItem.Quantity,
                                    taxesEnabled ? itemProduct.TaxRate : 0m,
                                    itemProduct.UnitType == UnitType.Weight ? requestItem.Quantity : null);
                            })
                            .ToList();

                        if (storeId != Guid.Empty)
                        {
                            foreach (var item in saleItems)
                            {
                                var deducted = await _storeInventoryRepository.TryDeductStockAtomicallyAsync(storeId, item.ProductId, item.Quantity, ct);

                                if (!deducted)
                                {
                                    throw new InsufficientStockException($"Insufficient stock for product {productDict[item.ProductId].Name}.");
                                }
                            }
                        }

                        // Allocate the receipt number after the inventory row locks acquired
                        // by TryDeductStockAtomicallyAsync: those locks serialize concurrent
                        // sales on the same store inventory, so the count query below sees
                        // committed receipts and yields distinct sequences. Residual race:
                        // same-store sales on different products are not serialized and can
                        // still collide on (StoreId, ReceiptNumber) — handled by the
                        // unique-violation retry loop around this transaction.
                        var (receiptDayStartUtc, receiptDayEndUtc) = GetReceiptDayBounds(now, storeTimeZone);
                        var receiptSequence = await _saleRepository.GetDailyReceiptCountAsync(storeId, receiptDayStartUtc, receiptDayEndUtc, ct) + 1;
                        var receiptNumber = BuildReceiptNumber(now, storeTimeZone, receiptSequence);

                        if (storeId != Guid.Empty)
                        {
                            foreach (var item in saleItems)
                            {
                                await _stockMovementRepository.AddAsync(new StockMovement
                                {
                                    Id = Guid.NewGuid(),
                                    ProductId = item.ProductId,
                                    StoreId = storeId,
                                    Quantity = item.Quantity,
                                    Type = MovementType.Outbound,
                                    CreatedAt = now,
                                    UserId = cashierId,
                                    Notes = $"POS Sale {receiptNumber}"
                                }, ct);
                            }
                        }

                        var newSale = new Sale(
                                        Guid.NewGuid(),
                                        request.ExternalId,
                                        storeId,
                                        receiptNumber,
                                        cashierId,
                                        cashierName,
                                        0m,
                                        0m,
                                        0m,
                                        0m,
                                        0m,
                                        SaleStatus.Completed,
                                        now);
                        newSale.Items = saleItems;
                        newSale.CalculateTotals();
                        newSale.Complete(paymentMethod, request.CashTendered);
                        if (customer is not null)
                        {
                            newSale.AssignCustomer(customer);
                        }

                        await _saleRepository.AddAsync(newSale, ct);

                        if (isCashPayment)
                        {
                            await _cashShiftService.RecordSaleAsync(cashierId, newSale.Id, newSale.Total, ct);
                        }

                        await _unitOfWork.SaveChangesAsync(ct);

                        sale = newSale;

                        return true;
                    }, cancellationToken);

                    break;
                }
                catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex) && attempt < MaxReceiptNumberingAttempts)
                {
                    // The transaction rolled back: drop every tracked (never
                    // persisted) entity so the retry inserts a clean graph, then
                    // re-read the receipt count on the next attempt.
                    _unitOfWork.ClearChangeTracker();
                }
            }

            if (storeId != Guid.Empty)
            {
                await _stockVersionService.BumpAsync(storeId, cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Backstop only: no tracked StoreInventory writes remain on this path.
            // Tracked CashShift updates (xmin rowversion) can still surface here.
            throw new StockConcurrencyException("The product stock was modified by another transaction. Please try again.", ex);
        }
        catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
        {
            // Retry budget exhausted: the receipt number stayed contested for
            // every attempt. Typed conflict, mapped to HTTP 409 — never a 500.
            throw new ReceiptNumberConflictException(
                "No se pudo asignar un número de recibo único después de varios intentos. Reintentá la venta.", ex);
        }

        var createdSale = await GetSaleByIdAsync(sale!.Id, cancellationToken)
            ?? throw new InvalidOperationException("Created sale could not be loaded.");

        return new CreateSaleResult(createdSale, true);
    }

    public async Task<SaleResponse> VoidSaleAsync(Guid saleId, Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            var sale = await _saleRepository.GetWithItemsAsync(saleId, cancellationToken);

            if (sale is null)
            {
                throw new DomainValidationException("Sale not found.");
            }

            await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                sale.Void();

                foreach (var item in sale.Items.OrderBy(i => i.ProductId))
                {
                    if (sale.StoreId.HasValue && sale.StoreId.Value != Guid.Empty)
                    {
                        var restored = await _storeInventoryRepository.TryRestoreStockAtomicallyAsync(sale.StoreId.Value, item.ProductId, item.Quantity, ct);

                        if (!restored)
                        {
                            continue;
                        }

                        await _stockMovementRepository.AddAsync(new StockMovement
                        {
                            Id = Guid.NewGuid(),
                            ProductId = item.ProductId,
                            StoreId = sale.StoreId.Value,
                            Quantity = item.Quantity,
                            Type = MovementType.Inbound,
                            CreatedAt = now,
                            UserId = userId,
                            Notes = $"POS Sale voided: {sale.ReceiptNumber}"
                        }, ct);
                    }
                }

                _saleRepository.Update(sale);

                if (sale.PaymentMethod == PaymentMethod.Cash)
                {
                    await _cashShiftService.RecordVoidAsync(sale.Id, sale.Total, ct);
                }

                await _unitOfWork.SaveChangesAsync(ct);

                return true;
            }, cancellationToken);

            if (sale.StoreId.HasValue && sale.StoreId.Value != Guid.Empty)
            {
                await _stockVersionService.BumpAsync(sale.StoreId.Value, cancellationToken);
            }

            return MapSaleResponse(sale);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new StockConcurrencyException("The product stock was modified by another transaction. Please try again.", ex);
        }
    }

    public async Task<PaginatedResponse<SaleResponse>> GetSalesAsync(
        string? search,
        int page,
        int pageSize,
        DateTime? fromDate,
        DateTime? toDate,
        Guid? storeId = null,
        CancellationToken cancellationToken = default)
    {
        // Store-local day bounds (spec sales-history-date-range-143): the date
        // picker sends unqualified calendar dates, so with a configured store
        // timezone they are the store's local wall clock — a sale at 23:30
        // local stays under its local calendar day instead of leaking into the
        // next UTC day. Stores without a resolvable timezone keep the legacy
        // UTC-day interpretation.
        TimeZoneInfo? storeTimeZone = null;
        if (storeId.HasValue && storeId.Value != Guid.Empty)
        {
            var storeSettings = await _storeSettingsRepository.GetByStoreIdAsync(storeId.Value, cancellationToken);
            storeTimeZone = TryResolveTimeZone(storeSettings?.Timezone);
        }

        var (fromUtc, toUtcExclusive) = ResolveSalesHistoryBounds(fromDate, toDate, storeTimeZone);

        var (items, total) = await _saleRepository.GetSalesPaginatedAsync(
            search, page, pageSize, fromUtc, toUtcExclusive, storeId, cancellationToken);

        return new PaginatedResponse<SaleResponse>
        {
            Items = items.Select(MapSaleResponse).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        };
    }

    public async Task<SalesStatsResponse> GetSalesStatsAsync(Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var periods = await ComputeStatsPeriodsAsync(storeId, cancellationToken);

        var currentStats = await _saleRepository.GetStatsForPeriodAsync(storeId, periods.CurrentStartUtc, periods.NowUtc, cancellationToken);
        var currentRevenue = currentStats.TotalRevenue;
        var currentCount = currentStats.TotalSales;
        var currentAvg = currentStats.AverageTicket;

        var prevStats = await _saleRepository.GetStatsForPeriodAsync(storeId, periods.PreviousStartUtc, periods.PreviousEndUtc, cancellationToken);
        var prevRevenue = prevStats.TotalRevenue;
        var prevCount = prevStats.TotalSales;
        var prevAvg = prevStats.AverageTicket;

        decimal? revenueChange = prevRevenue > 0 ? ((currentRevenue - prevRevenue) / prevRevenue) * 100 : null;
        decimal? transactionChange = prevCount > 0 ? ((decimal)(currentCount - prevCount) / prevCount) * 100 : null;
        decimal? avgChange = prevAvg > 0 ? ((currentAvg - prevAvg) / prevAvg) * 100 : null;

        var lowStockItems = await _storeInventoryRepository.GetLowStockAsync(storeId, 10, cancellationToken);
        var lowStockCount = lowStockItems.Count(si => si.Stock > 0);

        var byMethod = await _saleRepository.GetStatsByPaymentMethodForPeriodAsync(storeId, periods.CurrentStartUtc, periods.NowUtc, cancellationToken);
        var byPaymentMethod = byMethod
            .Select(m => new PaymentMethodStatsItem
            {
                PaymentMethod = m.Method.ToString(),
                Revenue = m.Revenue,
                TransactionCount = m.Count
            })
            .ToList();

        return new SalesStatsResponse
        {
            TotalRevenue = currentRevenue,
            TransactionCount = currentCount,
            AverageSale = currentAvg,
            RevenueChangePercent = revenueChange,
            TransactionChangePercent = transactionChange,
            AvgSaleChangePercent = avgChange,
            LowStockCount = lowStockCount,
            ByPaymentMethod = byPaymentMethod
        };
    }

    // Month-to-date comparison buckets for GetSalesStatsAsync (task
    // storelocal-bounds-siblings, same mechanism PR #600 fixed for the
    // sales-history filter and the dashboard turnover windows). With a
    // configured store timezone both month starts anchor at store-local
    // midnights, so a sale at month-end 23:30 local stays under its local
    // month instead of leaking into the next UTC month's bucket. The previous
    // bucket keeps the legacy month-to-date alignment: it spans the first
    // localNow.Day whole local days of the previous month. Stores without a
    // resolvable timezone keep the legacy UTC month buckets.
    internal Task<SalesStatsPeriodsUtc> ComputeStatsPeriodsAsync(Guid? storeId, CancellationToken cancellationToken)
        => ComputeStatsPeriodsAsync(storeId, _timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

    // nowUtc overload is the test seam: the production path always passes the
    // current instant, unit tests pass a fixed one for deterministic buckets.
    internal async Task<SalesStatsPeriodsUtc> ComputeStatsPeriodsAsync(Guid? storeId, DateTime nowUtc, CancellationToken cancellationToken)
    {
        TimeZoneInfo? storeTimeZone = null;
        if (storeId.HasValue && storeId.Value != Guid.Empty)
        {
            var storeSettings = await _storeSettingsRepository.GetByStoreIdAsync(storeId.Value, cancellationToken);
            storeTimeZone = TryResolveTimeZone(storeSettings?.Timezone);
        }

        if (storeTimeZone is null)
        {
            var utcCurrentStart = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var utcPreviousStart = utcCurrentStart.AddMonths(-1);
            return new SalesStatsPeriodsUtc
            {
                NowUtc = nowUtc,
                CurrentStartUtc = utcCurrentStart,
                PreviousStartUtc = utcPreviousStart,
                PreviousEndUtc = utcPreviousStart.AddDays(nowUtc.Day),
            };
        }

        var localToday = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, storeTimeZone).Date;
        var localCurrentStart = new DateTime(localToday.Year, localToday.Month, 1);
        var localPreviousStart = localCurrentStart.AddMonths(-1);
        return new SalesStatsPeriodsUtc
        {
            NowUtc = nowUtc,
            CurrentStartUtc = ConvertLocalToUtc(localCurrentStart, storeTimeZone),
            PreviousStartUtc = ConvertLocalToUtc(localPreviousStart, storeTimeZone),
            PreviousEndUtc = ConvertLocalToUtc(localPreviousStart.AddDays(localToday.Day), storeTimeZone),
        };
    }

    public async Task<SaleResponse?> GetSaleByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var sale = await _saleRepository.GetWithItemsAsync(id, cancellationToken);
        return sale is null ? null : MapSaleResponse(sale);
    }

    public async Task<SaleResponse?> GetSaleByExternalIdAsync(Guid externalId, CancellationToken cancellationToken = default)
    {
        var sale = await _saleRepository.GetByExternalIdAsync(externalId, cancellationToken);
        if (sale is null) return null;
        var saleWithItems = await _saleRepository.GetWithItemsAsync(sale.Id, cancellationToken);
        return saleWithItems is null ? null : MapSaleResponse(saleWithItems);
    }

    public async Task<SaleResponse> CreateSaleFromOrderAsync(EcommerceOrder order, string? processedByUserId, bool stockMovementAlreadyRecorded, CancellationToken cancellationToken = default)
    {
        // Same fail-fast as the POS path (task-saleitem-taxrate-hardfail), applied
        // to the tax rate each order item would stamp on its sale line: the
        // order→sale conversion is a sale-creation entry point (manager "mark
        // paid" and the MercadoPago payment webhook both land here), so an order
        // snapshot carrying an out-of-range legacy rate must not become a
        // completed sale. Throwing DomainValidationException inside the caller's
        // transaction rolls the stock deductions and the status transition back.
        foreach (var item in order.Items)
        {
            EnsureSellableTaxRate(item.ProductName, item.TaxRate);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var orderStoreId = order.StoreId;
        var storeSettings = await _storeSettingsRepository.GetByStoreIdAsync(orderStoreId, cancellationToken);
        var storeTimeZone = TryResolveTimeZone(storeSettings?.Timezone);

        var (receiptDayStartUtc, receiptDayEndUtc) = GetReceiptDayBounds(now, storeTimeZone);
        var receiptSequence = await _saleRepository.GetDailyReceiptCountAsync(orderStoreId, receiptDayStartUtc, receiptDayEndUtc, cancellationToken) + 1;
        var receiptNumber = BuildReceiptNumber(now, storeTimeZone, receiptSequence);

        var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
        var resolvedPrices = await _priceResolver.GetPricesAsync(productIds, order.StoreId, cancellationToken);

        var saleItems = new List<SaleItem>();
        foreach (var item in order.Items)
        {
            var unitPrice = resolvedPrices.GetValueOrDefault(item.ProductId);
            if (unitPrice <= 0)
            {
                throw new DomainValidationException($"Product {item.ProductName} has no price configured for this store.");
            }

            saleItems.Add(new SaleItem(
                Guid.NewGuid(),
                item.ProductId,
                item.ProductName,
                item.Barcode,
                item.UnitPrice,
                item.Quantity,
                item.TaxRate,
                lineTotal: item.LineTotal));
        }

        Guid? cashierId = null;
        string? cashierName = null;
        var stockMovementStoreId = order.StoreId;

        if (!string.IsNullOrEmpty(processedByUserId) && Guid.TryParse(processedByUserId, out var parsedGuid))
        {
            cashierId = parsedGuid;
            var user = await _userRepository.GetByIdAsync(parsedGuid, cancellationToken);
            cashierName = user?.FullName;
        }

        // task-pickup-cash-payment: the sale carries the order's payment method.
        // Cash is collected at the counter, so marking a Cash order Paid requires
        // an open shift for the cashier — exactly like any POS cash sale — and
        // records into it below; a missing shift fails the whole mark-paid
        // (DomainValidationException inside the caller's transaction rolls the
        // stock deductions and the status transition back). The webhook path
        // passes processedByUserId null: Cash orders have no MercadoPago
        // transaction, so it can never resolve one — skip the shift defensively.
        var isCashPayment = order.PaymentMethod == PaymentMethod.Cash;
        if (isCashPayment && cashierId.HasValue)
        {
            var hasOpenShift = await _cashShiftService.HasOpenShiftAsync(cashierId.Value, cancellationToken);
            if (!hasOpenShift)
            {
                throw new DomainValidationException("Abrí la caja para cobrar en efectivo.");
            }
        }

        var sale = new Sale(
            Guid.NewGuid(),
            order.Id,
            order.StoreId,
            receiptNumber,
            cashierId,
            cashierName ?? "Unknown",
            order.SubTotal,
            order.TaxTotal,
            order.Total,
            0m,
            0m,
            SaleStatus.Completed,
            now,
            "Ecommerce",
            order.PaymentMethod);
        sale.LinkToOrder(order.Id);
        sale.Items = saleItems;

        await _saleRepository.AddAsync(sale, cancellationToken);

        if (isCashPayment && cashierId.HasValue)
        {
            // Same shift-recording mechanism as the POS path
            // (CreateSaleAsync): the collected cash must land in the open
            // shift's expected balance. Same transaction, so a shift failure
            // rolls the sale back.
            await _cashShiftService.RecordSaleAsync(cashierId.Value, sale.Id, sale.Total, cancellationToken);
        }

        // #757: a reserved order already wrote its outbound movement at placement
        // ("Order {token} reserved"); consuming the reservation must not log the
        // units leaving a second time. Only deduct-now orders record it here.
        if (!stockMovementAlreadyRecorded)
        {
            foreach (var item in order.Items)
            {
                await _stockMovementRepository.AddAsync(new StockMovement
                {
                    Id = Guid.NewGuid(),
                    ProductId = item.ProductId,
                    StoreId = stockMovementStoreId,
                    Quantity = item.Quantity,
                    Type = MovementType.Outbound,
                    CreatedAt = now,
                    UserId = cashierId,
                    Notes = $"Ecommerce Order {order.OrderToken}"
                }, cancellationToken);
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _stockVersionService.BumpAsync(order.StoreId, cancellationToken);

        return MapSaleResponse(sale);
    }

    internal static TimeZoneInfo? TryResolveTimeZone(string? configuredTimezone)
    {
        if (string.IsNullOrWhiteSpace(configuredTimezone))
        {
            return null;
        }

        try
        {
            return TZConvert.GetTimeZoneInfo(configuredTimezone);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Local-day filter bounds (spec sales-history-date-range-143). The client
    // sends each bound as the picked calendar date at midnight, unqualified.
    // With a resolvable store timezone both bounds are read as store-local
    // wall clock: Desde converts to the UTC instant of D 00:00 local
    // (inclusive), Hasta expands to the whole local day D — exclusive at
    // D+1 00:00 local — so a late-evening local sale never lands on the
    // neighbor day. An explicitly qualified UTC input (Kind=Utc) passes
    // through unchanged in either interpretation. Stores without a resolvable
    // timezone keep the legacy UTC-day reading: unqualified input labeled UTC,
    // Hasta expanded to the inclusive UTC calendar day.
    //
    // This is THE shared local-day bound convention: the cash-shift history
    // filters apply the same rule via this helper (spec cash-management-026,
    // "the same convention as the sales-history date filter").
    internal static (DateTime? FromUtc, DateTime? ToUtcExclusive) ResolveSalesHistoryBounds(
        DateTime? fromDate, DateTime? toDate, TimeZoneInfo? storeTimeZone)
    {
        if (storeTimeZone is null)
        {
            return (
                fromDate.HasValue ? EnsureUtc(fromDate.Value) : (DateTime?)null,
                toDate.HasValue ? EnsureUtc(toDate.Value).Date.AddDays(1) : (DateTime?)null);
        }

        var fromUtc = fromDate.HasValue ? ConvertBoundToUtc(fromDate.Value, storeTimeZone) : (DateTime?)null;
        var toUtcExclusive = toDate.HasValue
            ? ConvertLocalToUtc(toDate.Value.Date.AddDays(1), storeTimeZone)
            : (DateTime?)null;
        return (fromUtc, toUtcExclusive);
    }

    // Mirrors the repositories' EnsureUtc: Unspecified (date-picker input
    // without a designator) reads as UTC; Local is converted; Utc passes
    // through. Legacy no-timezone path only.
    private static DateTime EnsureUtc(DateTime value)
    {
        if (value.Kind == DateTimeKind.Utc)
            return value;
        if (value.Kind == DateTimeKind.Local)
            return value.ToUniversalTime();
        return DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    private static DateTime ConvertBoundToUtc(DateTime value, TimeZoneInfo storeTimeZone)
        => value.Kind == DateTimeKind.Utc ? value : ConvertLocalToUtc(value, storeTimeZone);

    private static DateTime ConvertLocalToUtc(DateTime localDate, TimeZoneInfo storeTimeZone)
    {
        var unspecified = DateTime.SpecifyKind(localDate, DateTimeKind.Unspecified);
        // Midnight can only fall inside a DST gap in exotic zones; treat the
        // gap start's offset as authoritative so we still get a valid instant.
        return storeTimeZone.IsInvalidTime(unspecified)
            ? unspecified - storeTimeZone.GetUtcOffset(unspecified)
            : TimeZoneInfo.ConvertTimeToUtc(unspecified, storeTimeZone);
    }

    internal static string BuildReceiptNumber(DateTime utcNow, TimeZoneInfo? storeTimeZone, int receiptSequence)
    {
        var receiptDate = storeTimeZone is null
            ? utcNow
            : TimeZoneInfo.ConvertTimeFromUtc(utcNow, storeTimeZone);
        return $"T001-{receiptDate:yyyyMMdd}-{receiptSequence:D4}";
    }

    // Returns the UTC instants bounding the calendar day used for the receipt
    // number's date segment: the store-local day when a timezone resolves,
    // otherwise the UTC day (legacy fallback). Keeping both bounds in UTC lets
    // the sequence count query hit the CreatedAt index directly.
    internal static (DateTime FromUtc, DateTime ToUtcExclusive) GetReceiptDayBounds(DateTime utcNow, TimeZoneInfo? storeTimeZone)
    {
        if (storeTimeZone is null)
        {
            var utcDayStart = utcNow.Date;
            return (utcDayStart, utcDayStart.AddDays(1));
        }

        var localDate = TimeZoneInfo.ConvertTimeFromUtc(utcNow, storeTimeZone).Date;
        var fromUtc = ConvertLocalToUtc(localDate, storeTimeZone);
        var toUtc = ConvertLocalToUtc(localDate.AddDays(1), storeTimeZone);
        return (fromUtc, toUtc);
    }

    private static PaymentMethod ParsePaymentMethod(string? value) =>
        Enum.TryParse<PaymentMethod>(value, ignoreCase: true, out var parsed)
            ? parsed
            : throw new DomainValidationException($"Unsupported payment method: {value}");

    /// <summary>
    /// Hard-fails a sale line whose product carries an out-of-range stored tax
    /// rate (Option A, task-saleitem-taxrate-hardfail; product-owner decision
    /// 2026-10-02). A legacy row outside the 0..1 fraction would be sold with
    /// garbage IVA computed into the total, and spec product-tax-rate-input-141
    /// forbids rewriting stored rows because the intended value cannot be
    /// inferred. The message directs the manager to the inventory edit form,
    /// which already blocks saving until the rate is corrected. Shared by every
    /// sale-creation entry point so the wording stays identical.
    /// </summary>
    private static void EnsureSellableTaxRate(string productName, decimal taxRate)
    {
        if (!TaxRateSemantics.IsValidFraction(taxRate))
        {
            throw new DomainValidationException(
                $"Product {productName} has an out-of-range tax rate ({TaxRateSemantics.PercentFromFraction(taxRate):0.##}%). " +
                "The sale was refused: a manager must correct the product's tax rate in Inventory before it can be sold (valid range 0%–100%).");
        }
    }

    private static SaleResponse MapSaleResponse(Sale sale)
    {
        return new SaleResponse
        {
            Id = sale.Id,
            ExternalId = sale.ExternalId,
            ReceiptNumber = sale.ReceiptNumber,
            Items = sale.Items
                .OrderBy(i => i.ProductName)
                .Select(i => new SaleItemResponse
                {
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    Weight = i.Weight,
                    TaxRate = i.TaxRate,
                    LineTotal = i.LineTotal
                })
                .ToList(),
            SubTotal = sale.SubTotal,
            TaxTotal = sale.TaxTotal,
            Total = sale.Total,
            CashTendered = sale.CashTendered,
            ChangeGiven = sale.ChangeGiven,
            CashierName = sale.CashierName ?? sale.Cashier?.FullName ?? "Unknown",
            Status = sale.Status.ToString(),
            CreatedAt = sale.CreatedAt,
            Source = sale.Source,
            PaymentMethod = sale.PaymentMethod.ToString(),
            StoreId = sale.StoreId,
            CustomerId = sale.CustomerId,
            CustomerName = sale.CustomerName,
            CustomerDocument = sale.CustomerDocument
        };
    }

    /// <summary>
    /// Resolves the POS-selected customer. Null id means "Consumidor Final" (no customer).
    /// A customer from another store, or an unknown id, is rejected before anything is
    /// persisted (and, on the card path, before the card is charged; see SalesController).
    /// </summary>
    public async Task<StoreCustomer?> ResolveCustomerAsync(Guid storeId, Guid? customerId, CancellationToken cancellationToken = default)
    {
        if (customerId is null || customerId == Guid.Empty)
        {
            return null;
        }

        if (_storeCustomerRepository is null || storeId == Guid.Empty)
        {
            throw new DomainValidationException("No se puede asociar un cliente a esta venta.");
        }

        return await _storeCustomerRepository.GetForStoreAsync(storeId, customerId.Value, cancellationToken)
            ?? throw new DomainValidationException("El cliente seleccionado no existe en esta tienda.");
    }
}

public sealed record CreateSaleResult(SaleResponse Sale, bool Created);

/// <summary>
/// Month-to-date comparison buckets for the sales stats, already resolved to
/// UTC instants. The current bucket is [CurrentStartUtc, NowUtc); the previous
/// one [PreviousStartUtc, PreviousEndUtc). The month starts anchor at
/// store-local midnights when the store has a resolvable timezone and at UTC
/// midnights otherwise; the windows share the legacy month-to-date alignment,
/// so no sale counts toward both months.
/// </summary>
internal sealed record SalesStatsPeriodsUtc
{
    public DateTime NowUtc { get; init; }
    public DateTime CurrentStartUtc { get; init; }
    public DateTime PreviousStartUtc { get; init; }
    public DateTime PreviousEndUtc { get; init; }
}
