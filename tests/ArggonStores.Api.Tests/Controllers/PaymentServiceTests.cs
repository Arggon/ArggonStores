using System.Text.Json;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Sales;
using ArggonStores.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using MercadoPago.Config;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
using MercadoPago.Resource.Preference;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Controllers;

public class PaymentServiceTests
{
    [Fact]
    public async Task CreatePaymentPreferenceAsync_ReturnsInitPoint_AndSetsProviderReference()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);
        var order = CreateOrder();
        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();

        MercadoPago.Config.MercadoPagoConfig.AccessToken = "test-token";

        var preferenceClient = CreatePreferenceClient(new Preference
        {
            Id = "pref_123",
            InitPoint = "https://checkout.mercadopago.com/init-point",
            SandboxInitPoint = "https://sandbox.mercadopago.com/init-point"
        });

        var paymentClient = new PaymentClient(new StubMercadoPagoHttpClient("{}"));

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            preferenceClient,
            paymentClient,
            new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings
                {
                    AccessToken = "test-token",
                    Mode = "sandbox"
                }
            },
            NullLogger<PaymentService>.Instance);

        var (initPoint, preferenceId) = await service.CreatePaymentPreferenceAsync(order.Id, order);

        Assert.Equal("https://sandbox.mercadopago.com/init-point", initPoint);
        Assert.Equal("pref_123", preferenceId);

        var transaction = await context.PaymentTransactions.SingleAsync();
        Assert.Equal("pref_123", transaction.ProviderReference);
        Assert.Equal(PaymentStatus.Pending, transaction.Status);
    }

    [Fact]
    public async Task UpdateOrderStatusAsync_WhenSetToPaid_UpdatesPaymentAndOrderStatus()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);
        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var store = new Store
        {
            Id = storeId,
            Name = "Test Store",
            Address = "123 Test St",
            Subdomain = "test",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        var inventory = new StoreInventory
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            ProductId = productId,
            Stock = 100m,
            MinStock = 10,
            UpdatedAt = DateTime.UtcNow
        };
        var order = CreateOrder(storeId, productId);
        await context.Stores.AddAsync(store);
        await context.StoreInventories.AddAsync(inventory);
        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();

        var orderRepo = new OrderRepository(context);
        var saleRepo = new SaleRepository(context);
        var inventoryRepo = new StoreInventoryRepository(context);
        var stockMovementRepo = new StockMovementRepository(context);
        var uow = new UnitOfWork(context);
        var cartRepo = new CartRepository(context);
        var orderService = new OrderService(orderRepo, saleRepo, inventoryRepo, stockMovementRepo, uow, cartRepo, new FakeSaleService());

        var updatedOrder = await orderService.UpdateOrderStatusAsync(order.Id, "Paid", "webhook-user");

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Equal("Paid", updatedOrder.Status);
        Assert.Equal("Paid", updatedOrder.PaymentStatus);
        Assert.NotNull(order.PaidAt);
    }

    [Fact]
    public async Task CreatePosPaymentPreferenceAsync_WithValidData_ReturnsInitPointAndPreferenceId()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);
        var userId = Guid.NewGuid();

        await context.Users.AddAsync(new User
        {
            Id = userId,
            Username = "cashier_pos",
            PasswordHash = "hash",
            FullName = "Cashier POS",
            Role = UserRole.Cashier,
            StoreId = Guid.NewGuid(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        MercadoPago.Config.MercadoPagoConfig.AccessToken = "test-token";

        var preferenceClient = CreatePreferenceClient(new Preference
        {
            Id = "pref_pos_123",
            InitPoint = "https://checkout.mercadopago.com/init",
            SandboxInitPoint = "https://sandbox.mercadopago.com/init"
        });

        var paymentClient = new PaymentClient(new StubMercadoPagoHttpClient("{}"));

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            preferenceClient,
            paymentClient,
            new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings
                {
                    AccessToken = "test-token",
                    Mode = "sandbox"
                }
            },
            NullLogger<PaymentService>.Instance);

        var (initPoint, preferenceId) = await service.CreatePosPaymentPreferenceAsync(
            100.50m, "ext-ref-123", userId);

        Assert.Equal("https://sandbox.mercadopago.com/init", initPoint);
        Assert.Equal("pref_pos_123", preferenceId);
    }

    [Fact]
    public async Task CreatePosPaymentPreferenceAsync_MissingAccessToken_ThrowsInvalidOperationException()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);
        var userId = Guid.NewGuid();

        var preferenceClient = CreatePreferenceClient(new Preference());
        var paymentClient = new PaymentClient(new StubMercadoPagoHttpClient("{}"));

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            preferenceClient,
            paymentClient,
            new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings()
            },
            NullLogger<PaymentService>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreatePosPaymentPreferenceAsync(100m, "ext-ref", userId));

        Assert.Contains("access token", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreatePosPaymentPreferenceAsync_AmountZeroOrLess_ThrowsInvalidOperationException()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);

        var preferenceClient = CreatePreferenceClient(new Preference());
        var paymentClient = new PaymentClient(new StubMercadoPagoHttpClient("{}"));

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            preferenceClient,
            paymentClient,
            new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings
                {
                    AccessToken = "test-token"
                }
            },
            NullLogger<PaymentService>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreatePosPaymentPreferenceAsync(0m, "ext-ref", Guid.NewGuid()));

        Assert.Contains("Amount must be greater than zero", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreatePosPaymentPreferenceAsync_EmptyExternalReference_GeneratesGuid()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);
        var userId = Guid.NewGuid();

        await context.Users.AddAsync(new User
        {
            Id = userId,
            Username = "cashier_pos2",
            PasswordHash = "hash",
            FullName = "Cashier POS 2",
            Role = UserRole.Cashier,
            StoreId = Guid.NewGuid(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        MercadoPago.Config.MercadoPagoConfig.AccessToken = "test-token";

        var preferenceClient = CreatePreferenceClient(new Preference
        {
            Id = "pref_auto_ref",
            InitPoint = "https://checkout.mercadopago.com/init",
            SandboxInitPoint = "https://sandbox.mercadopago.com/init"
        });

        var paymentClient = new PaymentClient(new StubMercadoPagoHttpClient("{}"));

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            preferenceClient,
            paymentClient,
            new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings
                {
                    AccessToken = "test-token",
                    Mode = "sandbox"
                }
            },
            NullLogger<PaymentService>.Instance);

        var (initPoint, preferenceId) = await service.CreatePosPaymentPreferenceAsync(
            50m, "", userId);

        Assert.Equal("https://sandbox.mercadopago.com/init", initPoint);
        Assert.Equal("pref_auto_ref", preferenceId);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_MissingAccessToken_ReturnsError()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);

        var preferenceClient = CreatePreferenceClient(new Preference());
        var paymentClient = new PaymentClient(new StubMercadoPagoHttpClient("{}"));

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            preferenceClient,
            paymentClient,
            new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings()
            },
            NullLogger<PaymentService>.Instance);

        var (success, paymentId, statusDetail, errorMessage) = await service.ProcessCardPaymentAsync(
            "token", "visa", 1, null, "test@test.com", 100m, "ref-123");

        Assert.False(success);
        Assert.Null(paymentId);
        Assert.Null(statusDetail);
        Assert.Contains("access token", errorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_ValidPayment_ReturnsSuccess()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);

        var approvedPayment = JsonSerializer.Serialize(new
        {
            id = 98765L,
            status = "approved",
            status_detail = "accredited"
        });

        var preferenceClient = CreatePreferenceClient(new Preference());
        var paymentClient = new PaymentClient(new StubMercadoPagoHttpClient(approvedPayment));

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            preferenceClient,
            paymentClient,
            new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings
                {
                    AccessToken = "test-token"
                }
            },
            NullLogger<PaymentService>.Instance);

        MercadoPago.Config.MercadoPagoConfig.AccessToken = "test-token";

        var (success, paymentId, statusDetail, errorMessage) = await service.ProcessCardPaymentAsync(
            "valid_token", "visa", 3, "issuer_123", "cliente@test.com", 150.75m, "ext-ref-card");

        Assert.True(success);
        Assert.Equal(98765L, paymentId);
        Assert.Equal("accredited", statusDetail);
        Assert.Null(errorMessage);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_RejectedPayment_ReturnsFailureWithDetail()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);

        var rejectedPayment = JsonSerializer.Serialize(new
        {
            id = 54321L,
            status = "rejected",
            status_detail = "cc_rejected_other_reason"
        });

        var preferenceClient = CreatePreferenceClient(new Preference());
        var paymentClient = new PaymentClient(new StubMercadoPagoHttpClient(rejectedPayment));

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            preferenceClient,
            paymentClient,
            new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings
                {
                    AccessToken = "test-token"
                }
            },
            NullLogger<PaymentService>.Instance);

        MercadoPago.Config.MercadoPagoConfig.AccessToken = "test-token";

        var (success, paymentId, statusDetail, errorMessage) = await service.ProcessCardPaymentAsync(
            "rejected_token", "master", 1, null, "cliente@test.com", 50m, "ext-ref-rejected");

        Assert.False(success);
        Assert.Equal(54321L, paymentId);
        Assert.Equal("cc_rejected_other_reason", statusDetail);
        Assert.NotNull(errorMessage);
        Assert.Contains("rejected", errorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetPublicKey_ReturnsConfiguredKey()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);

        var preferenceClient = CreatePreferenceClient(new Preference());
        var paymentClient = new PaymentClient(new StubMercadoPagoHttpClient("{}"));

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            preferenceClient,
            paymentClient,
            new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings
                {
                    AccessToken = "test-token",
                    PublicKey = "MY_PUBLIC_KEY_123"
                }
            },
            NullLogger<PaymentService>.Instance);

        var publicKey = service.GetPublicKey();

        Assert.Equal("MY_PUBLIC_KEY_123", publicKey);
    }

    private static PosDbContext CreateContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        var context = new PosDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }

    private static EcommerceOrder CreateOrder(Guid? storeId = null, Guid? productId = null)
    {
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            FulfillmentMethod = FulfillmentMethod.Pickup,
            SubTotal = 10m,
            TaxTotal = 1m,
            Total = 11m,
            Status = EcommerceOrderStatus.PendingPayment,
            PaymentStatus = PaymentStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
            Items =
            [
                new EcommerceOrderItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = productId ?? Guid.NewGuid(),
                    ProductName = "Test Product",
                    Barcode = "1234567890",
                    UnitPrice = 10m,
                    Quantity = 1m,
                    TaxRate = 0.1m,
                    LineSubTotal = 10m,
                    LineTaxTotal = 1m,
                    LineTotal = 11m
                }
            ],
            PaymentTransactions =
            [
                new PaymentTransaction
                {
                    Id = Guid.NewGuid(),
                    Provider = "MercadoPago",
                    Amount = 11m,
                    Status = PaymentStatus.Pending,
                    CreatedAt = now
                }
            ]
        };

        return order;
    }

    private static PreferenceClient CreatePreferenceClient(Preference preference)
    {
        var responseContent = JsonSerializer.Serialize(new
        {
            id = preference.Id,
            init_point = preference.InitPoint,
            sandbox_init_point = preference.SandboxInitPoint
        });

        return new PreferenceClient(new StubMercadoPagoHttpClient(responseContent));
    }

    private sealed class StubMercadoPagoHttpClient(string content) : MercadoPago.Http.IHttpClient
    {
        public Task<MercadoPago.Http.MercadoPagoResponse> SendAsync(
            MercadoPago.Http.MercadoPagoRequest request,
            MercadoPago.Http.IRetryStrategy retryStrategy,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new MercadoPago.Http.MercadoPagoResponse(201, new Dictionary<string, string>(), content));
        }
    }

    private sealed class FakeStoreProductPriceResolver : IStoreProductPriceResolver
    {
        public Task<decimal> GetPriceAsync(Guid productId, Guid? storeId)
        {
            return Task.FromResult(0m);
        }

        public Task<Dictionary<Guid, decimal>> GetPricesAsync(IEnumerable<Guid> productIds, Guid? storeId)
        {
            return Task.FromResult(new Dictionary<Guid, decimal>());
        }

        public Task InvalidatePriceCacheAsync(Guid productId, Guid? storeId)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSaleService : ISaleService
    {
        public Task<CreateSaleResult?> CreateSaleAsync(Guid storeId, CreateSaleRequest request, Guid cashierId)
            => throw new NotImplementedException();

        public Task<SaleResponse> VoidSaleAsync(Guid saleId, Guid userId)
            => throw new NotImplementedException();

        public Task<PaginatedResponse<SaleResponse>> GetSalesAsync(string? search, int page, int pageSize, DateTime? fromDate, DateTime? toDate, Guid? storeId = null)
            => throw new NotImplementedException();

        public Task<SalesStatsResponse> GetSalesStatsAsync(Guid? storeId = null)
            => throw new NotImplementedException();

        public Task<SaleResponse?> GetSaleByIdAsync(Guid id)
            => throw new NotImplementedException();

        public Task<SaleResponse?> GetSaleByExternalIdAsync(Guid externalId)
            => throw new NotImplementedException();

        public Task<SaleResponse> CreateSaleFromOrderAsync(EcommerceOrder order, string? processedByUserId)
        {
            var now = DateTime.UtcNow;
            var allSales = new List<Sale>();
            var receiptSequence = allSales.Count + 1;
            var receiptNumber = $"T001-{now:yyyyMMdd}-{receiptSequence:D4}";

            var sale = new Sale
            {
                Id = Guid.NewGuid(),
                StoreId = order.StoreId,
                ReceiptNumber = receiptNumber,
                SubTotal = order.SubTotal,
                TaxTotal = order.TaxTotal,
                Total = order.Total,
                CashTendered = 0,
                ChangeGiven = 0,
                Status = SaleStatus.Completed,
                CreatedAt = now,
                Source = "Ecommerce",
                PaymentMethod = "MercadoPago",
                Items = order.Items.Select(i => new SaleItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    TaxRate = i.TaxRate,
                    LineTotal = i.LineTotal
                }).ToList()
            };

            return Task.FromResult(MapSaleResponse(sale));
        }

        private static SaleResponse MapSaleResponse(Sale sale)
        {
            return new SaleResponse
            {
                Id = sale.Id,
                ExternalId = sale.ExternalId,
                ReceiptNumber = sale.ReceiptNumber,
                Items = sale.Items.Select(i => new SaleItemResponse
                {
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    Weight = i.Weight,
                    TaxRate = i.TaxRate,
                    LineTotal = i.LineTotal
                }).ToList(),
                SubTotal = sale.SubTotal,
                TaxTotal = sale.TaxTotal,
                Total = sale.Total,
                CashTendered = sale.CashTendered,
                ChangeGiven = sale.ChangeGiven,
                CashierName = sale.CashierName ?? "Unknown",
                Status = sale.Status.ToString(),
                CreatedAt = sale.CreatedAt,
                Source = sale.Source,
                PaymentMethod = sale.PaymentMethod
            };
        }
    }
}
