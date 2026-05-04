using System.Text.Json;
using ArggonStores.Application.Services;
using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using MercadoPago.Config;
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

        MercadoPagoConfig.AccessToken = "test-token";

        var preferenceClient = CreatePreferenceClient(new Preference
        {
            Id = "pref_123",
            InitPoint = "https://checkout.mercadopago.com/init-point",
            SandboxInitPoint = "https://sandbox.mercadopago.com/init-point"
        });

        var service = new PaymentService(
            context,
            preferenceClient,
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

        var orderService = new OrderService(context, new SaleService(context, new FakeStoreProductPriceResolver()));

        var updatedOrder = await orderService.UpdateOrderStatusAsync(order.Id, "Paid", "webhook-user");

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Equal("Paid", updatedOrder.Status);
        Assert.Equal("Paid", updatedOrder.PaymentStatus);
        Assert.NotNull(order.PaidAt);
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
    }
}
