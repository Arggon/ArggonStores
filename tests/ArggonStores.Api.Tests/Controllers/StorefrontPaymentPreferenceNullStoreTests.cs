using ArggonStores.Api.Controllers;
using ArggonStores.Application.Cart;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #884 / PR #887: when the order's store cannot be loaded, CreatePaymentPreference
/// still builds a preference (gateway omits storefront back_urls) but must warn —
/// OrderId/StoreId only, no PII — so missing back_urls are diagnosable.
/// </summary>
public class StorefrontPaymentPreferenceNullStoreTests
{
    [Fact]
    public async Task CreatePaymentPreference_StoreMissing_LogsWarningAndPassesNullSubdomain()
    {
        var orderId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var order = new EcommerceOrder(
            orderId,
            storeId,
            Guid.NewGuid(),
            "tok-123",
            "Cliente",
            "cliente@example.com",
            null,
            FulfillmentMethod.Pickup,
            null,
            null,
            null,
            null,
            null,
            null,
            100m,
            0m,
            100m,
            DateTime.UtcNow);

        var orderService = new Mock<IOrderService>();
        orderService
            .Setup(s => s.ResolveStoreIdByOrderTokenAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(storeId);
        orderService
            .Setup(s => s.GetOrderEntityByTokenAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        var storeService = new Mock<IStoreService>();
        storeService
            .Setup(s => s.GetByIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreDto?)null);

        string? passedSubdomain = "sentinel";
        var paymentService = new Mock<IPaymentService>();
        paymentService
            .Setup(s => s.CreatePaymentPreferenceAsync(
                orderId, order, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, EcommerceOrder, string?, CancellationToken>((_, _, subdomain, _) =>
                passedSubdomain = subdomain)
            .ReturnsAsync(("https://mp.example/init", "pref-1"));

        var mercadoPagoResolver = new Mock<IStoreMercadoPagoResolver>();
        mercadoPagoResolver
            .Setup(s => s.ResolveAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreMercadoPagoCredentials?)null);

        var logger = new Mock<ILogger<StorefrontController>>();

        var controller = new StorefrontController(
            Mock.Of<IStorefrontProductService>(),
            Mock.Of<ICartService>(),
            orderService.Object,
            paymentService.Object,
            storeService.Object,
            Mock.Of<IStoreSettingsService>(),
            mercadoPagoResolver.Object,
            new TenantContext(NullLogger<TenantContext>.Instance),
            logger.Object);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
        controller.ControllerContext.HttpContext.Request.Headers["X-Order-Token"] = "tok-123";

        var result = await controller.CreatePaymentPreference(orderId);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<PaymentPreferenceResponse>(ok.Value);
        Assert.Equal("https://mp.example/init", body.InitPoint);
        Assert.Null(passedSubdomain);

        logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) =>
                    state.ToString()!.Contains(orderId.ToString(), StringComparison.Ordinal)
                    && state.ToString()!.Contains(storeId.ToString(), StringComparison.Ordinal)
                    && state.ToString()!.Contains("back_urls", StringComparison.OrdinalIgnoreCase)),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
}
