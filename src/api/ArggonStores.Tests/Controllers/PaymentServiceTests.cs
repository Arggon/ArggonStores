using System.Net;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Services;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Controllers;

public class PaymentServiceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task CreatePaymentPreferenceAsync_ReturnsInitPoint_AndSetsProviderReference()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);
        var order = CreateOrder();
        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();

        var handler = new StubHttpMessageHandler(
            HttpStatusCode.OK,
            JsonSerializer.Serialize(new
            {
                id = "pref_123",
                init_point = "https://checkout.mercadopago.com/init-point",
                sandbox_init_point = "https://sandbox.mercadopago.com/init-point",
                live_mode = false
            }, JsonOptions));

        var service = new PaymentService(
            context,
            new StubHttpClientFactory(new HttpClient(handler)
            {
                BaseAddress = new Uri("https://api.mercadopago.com")
            }),
            Options.Create(new PosSettings
            {
                CurrencyCode = "ARS",
                MercadoPago = new PosSettings.MercadoPagoSettings
                {
                    AccessToken = "test-token"
                }
            }).Value);

        var initPoint = await service.CreatePaymentPreferenceAsync(order.Id, order);

        Assert.Equal("https://sandbox.mercadopago.com/init-point", initPoint);

        var transaction = await context.PaymentTransactions.SingleAsync();
        Assert.Equal("pref_123", transaction.ProviderReference);
        Assert.Equal(PaymentStatus.Pending, transaction.Status);
    }

    [Fact]
    public async Task UpdateOrderStatusAsync_WhenSetToPaid_UpdatesPaymentAndOrderStatus()
    {
        var dbName = $"PaymentServiceTests_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);
        var order = CreateOrder();
        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();

        var orderService = new OrderService(context, new SaleService(context));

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

    private static EcommerceOrder CreateOrder()
    {
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder
        {
            Id = Guid.NewGuid(),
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
                    ProductId = Guid.NewGuid(),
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

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHttpMessageHandler(HttpStatusCode statusCode, string content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(content, Encoding.UTF8, "application/json")
            };

            return Task.FromResult(response);
        }
    }
}
