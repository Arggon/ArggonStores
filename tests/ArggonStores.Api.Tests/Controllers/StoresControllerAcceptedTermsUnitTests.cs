using System.Security.Claims;
using ArggonStores.Api.Controllers;
using ArggonStores.Application.Inventory;
using ArggonStores.Application.Legal;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Application.Products;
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

/// <summary>#1064b: GET accepted Terms body is store-scoped; missing acceptance → 404.</summary>
public class StoresControllerAcceptedTermsUnitTests
{
    private static StoresController CreateController(Mock<IMerchantAgreementAcceptanceService> agreements)
    {
        var controller = new StoresController(
            Mock.Of<IStoreService>(),
            agreements.Object,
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
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity())
            }
        };
        return controller;
    }

    [Fact]
    public async Task GetAcceptedTermsDocument_WhenMissing_Returns404()
    {
        var storeId = Guid.NewGuid();
        var agreements = new Mock<IMerchantAgreementAcceptanceService>(MockBehavior.Strict);
        agreements
            .Setup(s => s.GetAcceptedTermsDocumentAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((MerchantAgreementAcceptedDocumentDto?)null);

        var result = await CreateController(agreements).GetAcceptedTermsDocument(storeId);

        Assert.IsType<NotFoundResult>(result.Result);
        agreements.VerifyAll();
    }

    [Fact]
    public async Task GetAcceptedTermsDocument_WhenPresent_ReturnsOk()
    {
        var storeId = Guid.NewGuid();
        var dto = new MerchantAgreementAcceptedDocumentDto
        {
            Version = "2026-11-02-draft-3",
            Locale = "es-AR",
            Sha256 = new string('a', 64),
            AcceptedAtUtc = DateTimeOffset.Parse("2026-11-02T12:00:00Z"),
            BodyText = "body",
        };
        var agreements = new Mock<IMerchantAgreementAcceptanceService>(MockBehavior.Strict);
        agreements
            .Setup(s => s.GetAcceptedTermsDocumentAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        var result = await CreateController(agreements).GetAcceptedTermsDocument(storeId);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(dto, ok.Value);
        agreements.VerifyAll();
    }
}
