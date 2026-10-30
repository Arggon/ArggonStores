using System.Security.Claims;
using ArggonStores.Api.Controllers;
using ArggonStores.Application.Inventory;
using ArggonStores.Application.Legal;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Store;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Security P3 on #1020: GET /api/stores/agreement-versions must return 400 (not 500)
/// for an unsupported locale. Endpoint originated in #1009; hardening ships here.
/// </summary>
public class StoresControllerAgreementVersionsUnitTests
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
    public async Task GetAgreementVersions_UnsupportedLocale_Returns400()
    {
        var agreements = new Mock<IMerchantAgreementAcceptanceService>(MockBehavior.Strict);
        agreements
            .Setup(s => s.GetCurrentVersionsAsync("xx-ZZ", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainValidationException("Locale must be es-AR or en."));

        var controller = CreateController(agreements);

        var result = await controller.GetAgreementVersions("xx-ZZ");

        var bad = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status400BadRequest, bad.StatusCode);
        agreements.VerifyAll();
    }

    [Fact]
    public async Task GetAgreementVersions_SupportedLocale_ReturnsOk()
    {
        var dto = new MerchantAgreementCurrentVersionsDto
        {
            TermsVersion = "2026-10-28-draft-744",
            DpaVersion = "2026-10-28-draft-744",
            Locale = "es-AR",
            TermsSha256 = new string('a', 64),
            DpaSha256 = new string('b', 64),
            CheckboxLabelVersion = "1",
            TermsDocumentPath = "docs/es-AR/legal/acuerdo-con-el-comercio.md",
            DpaDocumentPath = "docs/es-AR/legal/anexo-encargado-tratamiento.md",
        };
        var agreements = new Mock<IMerchantAgreementAcceptanceService>(MockBehavior.Strict);
        agreements
            .Setup(s => s.GetCurrentVersionsAsync("es-AR", It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        var controller = CreateController(agreements);

        var result = await controller.GetAgreementVersions("es-AR");

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(dto, ok.Value);
        agreements.VerifyAll();
    }
}
