using ArggonStores.Shared.Billing;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>#1066 empty-state copy must not leak Billing:SubscriptionsEnabled or internal jargon.</summary>
public class SubscriptionPageTest : BunitContext
{
    private readonly Mock<ISubscriptionBillingClient> _billing = new();

    public SubscriptionPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_billing.Object);
    }

    [Fact]
    public void EmptyState_UsesPlainLanguage_NoRawConfigKey()
    {
        _billing
            .Setup(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSubscriptionDto?)null);

        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("data-testid=\"subscription-empty\"", cut.Markup));

        Assert.Contains("Todavía no hay suscripción", cut.Markup);
        Assert.Contains("Todavía no hay una suscripción para esta tienda", cut.Markup);
        Assert.Contains("Cuando la facturación de suscripción esté habilitada", cut.Markup);
        Assert.DoesNotContain("Billing:SubscriptionsEnabled", cut.Markup);
        Assert.DoesNotContain("fila de suscripción", cut.Markup);
        Assert.DoesNotContain("backend", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("servidor", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("#1066", cut.Markup);
        Assert.DoesNotContain("!", cut.Markup);
    }
}
