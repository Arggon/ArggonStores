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
    private static BillingController Create(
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
        return new BillingController(
            accessCache.Object,
            evaluator.Object,
            queries.Object,
            startPreapproval.Object,
            billing,
            TimeProvider.System);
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
    public void RequestBaja_SubscriptionsDisabled_Returns404()
    {
        var result = Create(selfServiceCancelEnabled: true, subscriptionsEnabled: false)
            .RequestBaja(new SubscriptionCancelRequest());
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public void RequestArrepentimiento_SubscriptionsDisabled_Returns404()
    {
        var result = Create(selfServiceCancelEnabled: true, subscriptionsEnabled: false)
            .RequestArrepentimiento(new SubscriptionCancelRequest());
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
        Assert.DoesNotContain("Contacto", body.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("24 h", body.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("#973", body.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RequestArrepentimiento_FlagOn_Returns501Until973WiresLifecycle()
    {
        var result = Create(selfServiceCancelEnabled: true)
            .RequestArrepentimiento(new SubscriptionCancelRequest { Reason = "Arrepentimiento" });
        var objectResult = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status501NotImplemented, objectResult.StatusCode);
        var body = Assert.IsType<SubscriptionActionResultDto>(objectResult.Value);
        Assert.False(body.Ok);
        Assert.Equal("Esta acción todavía no está disponible.", body.Message);
    }
}
