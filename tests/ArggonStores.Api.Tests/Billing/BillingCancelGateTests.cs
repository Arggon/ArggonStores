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
/// </summary>
public class BillingCancelGateTests
{
    private static BillingController Create(bool selfServiceCancelEnabled)
    {
        var queries = new Mock<ISubscriptionBillingQueries>(MockBehavior.Strict);
        var billing = Options.Create(new BillingOptions
        {
            SubscriptionsEnabled = true,
            SelfServiceCancelEnabled = selfServiceCancelEnabled,
        });
        return new BillingController(queries.Object, billing);
    }

    [Fact]
    public void RequestBaja_FlagOff_Returns404()
    {
        var result = Create(selfServiceCancelEnabled: false).RequestBaja(new SubscriptionCancelRequest());
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public void RequestArrepentimiento_FlagOff_Returns404()
    {
        var result = Create(selfServiceCancelEnabled: false).RequestArrepentimiento(new SubscriptionCancelRequest());
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public void RequestBaja_FlagOn_Returns501Until973WiresLifecycle()
    {
        var result = Create(selfServiceCancelEnabled: true).RequestBaja(new SubscriptionCancelRequest { Reason = "Baja" });
        var objectResult = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status501NotImplemented, objectResult.StatusCode);
        var body = Assert.IsType<SubscriptionActionResultDto>(objectResult.Value);
        Assert.False(body.Ok);
        Assert.Contains("todavía no está disponible", body.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RequestArrepentimiento_FlagOn_Returns501Until973WiresLifecycle()
    {
        var result = Create(selfServiceCancelEnabled: true)
            .RequestArrepentimiento(new SubscriptionCancelRequest { Reason = "Arrepentimiento" });
        var objectResult = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status501NotImplemented, objectResult.StatusCode);
    }
}
