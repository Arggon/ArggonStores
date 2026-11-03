using System.Security.Claims;
using ArggonStores.Api.Controllers;
using ArggonStores.Application.Billing;
using ArggonStores.Shared.Billing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing;

/// <summary>
/// #745 option A: baja/arrepentimiento POSTs stay 404 while SelfServiceCancelEnabled is off.
/// Keeps #1077 SubscriptionsEnabled flag-off 404s on the same endpoints.
/// </summary>
public class BillingCancelGateTests
{
    private static (BillingController Controller, Mock<IRequestSelfServiceCancelHandler> Handler) Create(
        bool selfServiceCancelEnabled,
        bool subscriptionsEnabled = true)
    {
        var queries = new Mock<ISubscriptionBillingQueries>(MockBehavior.Strict);
        var accessCache = new Mock<IStoreSubscriptionAccessCache>(MockBehavior.Strict);
        var evaluator = new Mock<IStoreAccessEvaluator>(MockBehavior.Strict);
        var billing = Options.Create(new BillingOptions
        {
            SubscriptionsEnabled = subscriptionsEnabled,
            SelfServiceCancelEnabled = selfServiceCancelEnabled,
        });
        var startPreapproval = new Mock<IStartPreapprovalHandler>(MockBehavior.Strict);
        var selfService = new Mock<IRequestSelfServiceCancelHandler>(MockBehavior.Strict);
        var controller = new BillingController(
            accessCache.Object,
            evaluator.Object,
            queries.Object,
            startPreapproval.Object,
            selfService.Object,
            billing,
            TimeProvider.System);
        return (controller, selfService);
    }

    [Fact]
    public async Task RequestBaja_FlagOff_Returns404()
    {
        var (controller, _) = Create(selfServiceCancelEnabled: false);
        var result = await controller.RequestBaja(new SubscriptionCancelRequest(), CancellationToken.None);
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task RequestArrepentimiento_FlagOff_Returns404()
    {
        var (controller, _) = Create(selfServiceCancelEnabled: false);
        var result = await controller.RequestArrepentimiento(new SubscriptionCancelRequest(), CancellationToken.None);
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task RequestBaja_SubscriptionsDisabled_Returns404()
    {
        var (controller, _) = Create(selfServiceCancelEnabled: true, subscriptionsEnabled: false);
        var result = await controller.RequestBaja(new SubscriptionCancelRequest(), CancellationToken.None);
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task RequestArrepentimiento_SubscriptionsDisabled_Returns404()
    {
        var (controller, _) = Create(selfServiceCancelEnabled: true, subscriptionsEnabled: false);
        var result = await controller.RequestArrepentimiento(new SubscriptionCancelRequest(), CancellationToken.None);
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task RequestBaja_FlagOn_WithoutStore_ReturnsForbid()
    {
        // Authenticated principal without StoreId → Forbid (handler never called).
        var (controller, handler) = Create(selfServiceCancelEnabled: true);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.Role, "Manager"),
                }, authenticationType: "test")),
            },
        };
        var result = await controller.RequestBaja(new SubscriptionCancelRequest { Reason = "Baja" }, CancellationToken.None);
        Assert.IsType<ForbidResult>(result.Result);
        handler.Verify(
            h => h.HandleAsync(It.IsAny<RequestSelfServiceCancelCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RequestBaja_FlagOn_WithStore_DelegatesToHandler()
    {
        var storeId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var (controller, handler) = Create(selfServiceCancelEnabled: true);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.Role, "Manager"),
                    new Claim("StoreId", storeId.ToString()),
                }, authenticationType: "test")),
            },
        };
        handler
            .Setup(h => h.HandleAsync(It.IsAny<RequestSelfServiceCancelCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RequestSelfServiceCancelResult.Ok(new SubscriptionActionResultDto
            {
                Ok = true,
                Message = "Baja registrada.",
                TramiteId = "BAJA-20261103-abc",
            }));

        var result = await controller.RequestBaja(new SubscriptionCancelRequest { Note = "x" }, CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<SubscriptionActionResultDto>(ok.Value);
        Assert.True(body.Ok);
        Assert.Equal("BAJA-20261103-abc", body.TramiteId);
        handler.Verify(h => h.HandleAsync(
            It.Is<RequestSelfServiceCancelCommand>(c =>
                c.StoreId == storeId
                && c.Kind == "Baja"
                && c.Note == "x"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
