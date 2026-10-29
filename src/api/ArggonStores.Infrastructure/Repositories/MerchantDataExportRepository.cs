using ArggonStores.Application.Export;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Export;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class MerchantDataExportRepository : IMerchantDataExportRepository
{
    /// <summary>Hard cap per section so a huge tenant cannot OOM the API.</summary>
    public const int MaxRowsPerSection = 50_000;

    private readonly PosDbContext _db;

    public MerchantDataExportRepository(PosDbContext db) => _db = db;

    public async Task<MerchantDataExportDocument?> BuildAsync(
        Guid storeId,
        DateTime exportedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var store = await _db.Stores.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken)
            .ConfigureAwait(false);
        if (store is null)
            return null;

        var settings = await _db.StoreSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StoreId == storeId, cancellationToken)
            .ConfigureAwait(false);

        var catalog = await (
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
            .Take(MaxRowsPerSection)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var customers = await _db.StoreCustomers.AsNoTracking()
            .Where(c => c.StoreId == storeId)
            .OrderBy(c => c.FullName)
            .Take(MaxRowsPerSection)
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

        // OrderToken deliberately omitted (capability secret).
        var orders = await _db.EcommerceOrders.AsNoTracking()
            .Where(o => o.StoreId == storeId)
            .OrderByDescending(o => o.CreatedAt)
            .Take(MaxRowsPerSection)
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

        var sales = await _db.Sales.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .OrderByDescending(s => s.CreatedAt)
            .Take(MaxRowsPerSection)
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

        // PasswordHash never projected.
        var staff = await _db.Users.AsNoTracking()
            .Where(u => u.StoreId == storeId)
            .OrderBy(u => u.Username)
            .Take(MaxRowsPerSection)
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
            FormatVersion = "1",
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
            Sales = sales,
            Staff = staff,
            Subscription = subscription,
        };
    }
}
