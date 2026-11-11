using System.Security.Claims;
using ArggonStores.Api.Controllers;
using ArggonStores.Application.Inventory;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Application.Products;
using ArggonStores.Application.Legal;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Calls StoresController.GetAll directly, without the MVC pipeline, so the
/// controller-level [RequireStore] filter does not run. This pins the action's own
/// guards (Security #913): no store claim gives Forbid(), a claim for a missing
/// store gives NotFound(), and a valid claim gives a one-item list.
/// </summary>
public class StoresControllerGetAllUnitTests
{
    private static StoresController CreateController(Mock<IStoreService> storeService, ClaimsPrincipal user)
    {
        var controller = new StoresController(
            storeService.Object,
            Mock.Of<IMerchantAgreementAcceptanceService>(),
            Mock.Of<IStoreProductService>(),
            Mock.Of<IStoreInventoryService>(),
            Mock.Of<IStoreProductPriceService>(),
            Mock.Of<IStockVersionService>(),
            Mock.Of<IStoreSettingsService>(),
            Mock.Of<IMercadoPagoOAuthService>(),
            Mock.Of<IMercadoPagoOAuthStateStore>(),
            Options.Create(new MercadoPagoApplicationSettings()),
            Mock.Of<IConfiguration>(),
            Mock.Of<IHostEnvironment>(),
            NullLogger<StoresController>.Instance);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = user }
        };
        return controller;
    }

    private static ClaimsPrincipal Manager(Guid? storeId)
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, "Manager") };
        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    [Fact]
    public async Task GetAll_WithoutStoreClaim_ReturnsForbidFromAction()
    {
        var storeService = new Mock<IStoreService>(MockBehavior.Strict);
        var controller = CreateController(storeService, Manager(null));

        var result = await controller.GetAll();

        Assert.IsType<ForbidResult>(result.Result);
        storeService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetAll_WithClaimForMissingStore_ReturnsNotFound()
    {
        var storeId = Guid.NewGuid();
        var storeService = new Mock<IStoreService>();
        storeService.Setup(s => s.GetSummaryByIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSummaryDto?)null);
        var controller = CreateController(storeService, Manager(storeId));

        var result = await controller.GetAll();

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task GetAll_WithValidClaim_ReturnsOneItemList()
    {
        var storeId = Guid.NewGuid();
        var storeService = new Mock<IStoreService>();
        storeService.Setup(s => s.GetSummaryByIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreSummaryDto { Id = storeId, Name = "Centro", Subdomain = "centro", IsActive = true });
        var controller = CreateController(storeService, Manager(storeId));

        var result = await controller.GetAll();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var stores = Assert.IsType<List<StoreSummaryDto>>(ok.Value);
        Assert.Equal(storeId, Assert.Single(stores).Id);
    }
}
