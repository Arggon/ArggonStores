using ArggonStores.Api.Controllers;
using ArggonStores.Api.Middleware;
using ArggonStores.Application.Cart;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Architect L1 / Security P3 (#1006 S1): action subdomain must match middleware-resolved key; mismatch → 400, no second DB lookup.
/// </summary>
public class StorefrontTenantMismatchTests
{
    [Fact]
    public async Task GetCategories_SubdomainMismatchWithMiddlewareTenant_Returns400WithoutStoreLookup()
    {
        var middlewareStore = Guid.NewGuid();
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        // Simulate middleware having registered the request tenant (not disposed for the request lifetime).
        var _ = tenant.RunAs(middlewareStore, "storefront-request");

        var storeService = new Mock<IStoreService>(MockBehavior.Strict);

        var controller = new StorefrontController(
            Mock.Of<IStorefrontProductService>(),
            Mock.Of<ICartService>(),
            Mock.Of<IOrderService>(),
            Mock.Of<IPaymentService>(),
            storeService.Object,
            Mock.Of<IStoreSettingsService>(),
            Mock.Of<IStoreMercadoPagoResolver>(),
            tenant,
            NullLogger<StorefrontController>.Instance);

        var http = new DefaultHttpContext();
        http.Items[TenantContextMiddleware.NormalizedSubdomainItemKey] = "resolved-store";
        controller.ControllerContext = new ControllerContext { HttpContext = http };

        var result = await controller.GetCategories("other-store");

        var bad = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal("Subdomain does not match the resolved storefront tenant.", bad.Value);
        storeService.Verify(s => s.GetBySubdomainAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
