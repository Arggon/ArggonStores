using ArggonStores.Api.Controllers;
using ArggonStores.Application.Cart;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// HTTP contract of the storefront order path's cart concurrency handling
/// (bug-storefront-order-post-500-races-cart-upsert-xmin-delete): the service
/// absorbs one conflict with a re-read retry (pinned at the seam in
/// OrderServiceUnitTests); when the retry budget is exhausted it raises the
/// typed CartConcurrencyException, which this controller must map to
/// 409 Conflict with a recoverable review-your-cart message — never a 500.
/// The retry/re-read behavior itself is owned by the service; here only the
/// exception-to-status mapping is under test, so IOrderService is mocked.
/// </summary>
public class StorefrontOrderConflictTests
{
    private const string Subdomain = "conflictstore";
    private const string ReviewYourCartMessage =
        "The order could not be created. Please review your cart and try again.";

    [Fact]
    public async Task CreateOrder_CartConcurrencyConflict_Returns409WithRecoverableMessage()
    {
        var orderService = new Mock<IOrderService>();
        orderService
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CartConcurrencyException(
                "The cart was modified while creating the order. Please review your cart and try again."));

        var controller = CreateController(orderService);
        var actionResult = await controller.CreateOrder(BuildOrderRequest(), Subdomain);

        var conflict = Assert.IsType<ConflictObjectResult>(actionResult.Result);
        Assert.Equal(ReviewYourCartMessage, conflict.Value);

        orderService.Verify(
            s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static StorefrontController CreateController(Mock<IOrderService> orderService)
    {
        var storeService = new Mock<IStoreService>();
        storeService
            .Setup(s => s.GetBySubdomainAsync(Subdomain, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreDto
            {
                Id = Guid.NewGuid(),
                Name = "Conflict Store",
                Subdomain = Subdomain,
                IsActive = true
            });

        var controller = new StorefrontController(
            new Mock<IStorefrontProductService>().Object,
            new Mock<ICartService>().Object,
            orderService.Object,
            new Mock<IPaymentService>().Object,
            storeService.Object,
            new Mock<IStoreSettingsService>().Object,
            new Mock<IStoreMercadoPagoResolver>().Object,
            new TenantContext(NullLogger<TenantContext>.Instance),
            NullLogger<StorefrontController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return controller;
    }

    private static CreateOrderRequest BuildOrderRequest() => new()
    {
        CartId = Guid.NewGuid(),
        CustomerName = "Jane Doe",
        CustomerEmail = "jane@example.com",
        FulfillmentMethod = "Pickup"
    };
}
