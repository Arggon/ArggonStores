using System.Security.Claims;
using ArggonStores.Api.Controllers;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Shared.Billing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Constancia;

/// <summary>#1207: constancia view/download APIs stay 404 while ConstanciaViewEnabled is off.</summary>
public class SubscriptionConstanciaViewGateTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid ConstanciaId = Guid.Parse("bbbbbbbb-cccc-dddd-eeee-ffffffffffff");

    private static (SubscriptionConstanciaController Controller, Mock<ISubscriptionConstanciaQueries> Queries)
        Create(bool viewEnabled, bool subscriptionsEnabled = true)
    {
        var queries = new Mock<ISubscriptionConstanciaQueries>(MockBehavior.Strict);
        var controller = new SubscriptionConstanciaController(
            queries.Object,
            Options.Create(new BillingOptions
            {
                SubscriptionsEnabled = subscriptionsEnabled,
                ConstanciaViewEnabled = viewEnabled,
            }));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.Role, "Manager"),
                    new Claim("StoreId", StoreId.ToString()),
                }, authenticationType: "test")),
            },
        };
        return (controller, queries);
    }

    [Fact]
    public async Task List_FlagOff_Returns404()
    {
        var (controller, queries) = Create(viewEnabled: false);
        var result = await controller.List(CancellationToken.None);
        Assert.IsType<NotFoundResult>(result.Result);
        queries.Verify(
            q => q.ListForStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Get_FlagOff_Returns404()
    {
        var (controller, queries) = Create(viewEnabled: false);
        var result = await controller.Get(ConstanciaId, CancellationToken.None);
        Assert.IsType<NotFoundResult>(result.Result);
        queries.Verify(
            q => q.GetForStoreAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Download_FlagOff_Returns404()
    {
        var (controller, queries) = Create(viewEnabled: false);
        var result = await controller.Download(ConstanciaId, CancellationToken.None);
        Assert.IsType<NotFoundResult>(result);
        queries.Verify(
            q => q.GetForStoreAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task List_SubscriptionsDisabled_Returns404()
    {
        var (controller, _) = Create(viewEnabled: true, subscriptionsEnabled: false);
        var result = await controller.List(CancellationToken.None);
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task List_FlagOn_ReturnsRowsForStore()
    {
        var (controller, queries) = Create(viewEnabled: true);
        var rows = new List<SubscriptionConstanciaSummaryDto>
        {
            new()
            {
                Id = ConstanciaId,
                Kind = "Baja",
                TramiteId = "BAJA-1",
                RequestedAt = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
            },
        };
        queries
            .Setup(q => q.ListForStoreAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

        var result = await controller.List(CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(rows, ok.Value);
    }

    [Fact]
    public async Task Download_FlagOn_ReturnsPdfFile()
    {
        var (controller, queries) = Create(viewEnabled: true);
        queries
            .Setup(q => q.GetForStoreAsync(StoreId, ConstanciaId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionConstanciaDetailDto
            {
                Id = ConstanciaId,
                Kind = "Baja",
                TramiteId = "BAJA-20261105-abc",
                RequestedAt = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
                ContentBody = "Constancia de prueba",
                TemplateKey = "art10ter.v1",
            });

        var result = await controller.Download(ConstanciaId, CancellationToken.None);
        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal("constancia-BAJA-20261105-abc.pdf", file.FileDownloadName);
        Assert.True(file.FileContents.Length > 4);
        // %PDF header
        Assert.Equal(0x25, file.FileContents[0]);
        Assert.Equal(0x50, file.FileContents[1]);
        Assert.Equal(0x44, file.FileContents[2]);
        Assert.Equal(0x46, file.FileContents[3]);
    }

    [Fact]
    public async Task Get_OtherStore_Returns404()
    {
        // Queries only see the JWT store; missing id → 404 (no cross-tenant leak).
        var (controller, queries) = Create(viewEnabled: true);
        queries
            .Setup(q => q.GetForStoreAsync(StoreId, ConstanciaId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstanciaDetailDto?)null);

        var result = await controller.Get(ConstanciaId, CancellationToken.None);
        Assert.IsType<NotFoundResult>(result.Result);
    }
}
