using ArggonStores.Web.Tests.Common;
using ArggonStores.Shared.Billing;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>#1066 empty-state copy + #1067 flag-off short-circuit (no billing data calls).</summary>
public class SubscriptionPageTest : BunitContext
{
    private readonly Mock<ISubscriptionBillingClient> _billing = new();
    private readonly Mock<IStoreAccessState> _access = new();

    public SubscriptionPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _access.SetupGet(a => a.Loaded).Returns(true);
        _access.SetupGet(a => a.SubscriptionsEnabled).Returns(true);
        _access.Setup(a => a.EnsureLoadedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Services.AddSingleton(_billing.Object);
        Services.AddSingleton(_access.Object);
        Services.AddReceptorBillingFakes();
    }

    [Fact]
    public void EmptyState_UsesPlainLanguage_NoRawConfigKey()
    {
        _billing.Setup(b => b.GetPublishedCatalogAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicBillingCatalogDto
            {
                SubscriptionsEnabled = true,
                SelfServiceCancelEnabled = false,
                Plans = Array.Empty<SubscriptionPlanDto>(),
            });
        _billing
            .Setup(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoreSubscriptionDto?)null);

        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("data-testid=\"subscription-empty\"", cut.Markup));

        Assert.Contains("Todavía no tenés una suscripción", cut.Markup);
        Assert.Contains("Cuando los planes estén disponibles para tu tienda", cut.Markup);
        Assert.Contains("acá vas a ver tu plan, su estado y los próximos cobros", cut.Markup);
        Assert.Contains("Tu plan, su estado y tus cobros.", cut.Markup);
        Assert.DoesNotContain("Billing:SubscriptionsEnabled", cut.Markup);
        Assert.DoesNotContain("fila de suscripción", cut.Markup);
        Assert.DoesNotContain("banda", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("registres tu tienda", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("backend", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("servidor", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("#1066", cut.Markup);
        Assert.DoesNotContain("!", cut.Markup);
        _billing.Verify(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void FlagOff_ShowsEmptyState_WithoutBillingCall()
    {
        _access.SetupGet(a => a.SubscriptionsEnabled).Returns(false);
        _billing
            .Setup(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreSubscriptionDto
            {
                Status = "Trial",
                PlanCode = "B0",
                PlanDisplayName = "Emprendedor",
                PlanAmountArs = 19999m,
                TrialEndsAt = DateTime.UtcNow.AddDays(30),
            });

        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("data-testid=\"subscription-empty\"", cut.Markup));

        Assert.Contains("Todavía no tenés una suscripción", cut.Markup);
        Assert.Contains("Cuando los planes estén disponibles para tu tienda", cut.Markup);
        Assert.DoesNotContain("Estado de la suscripción", cut.Markup);
        Assert.DoesNotContain("Emprendedor", cut.Markup);
        Assert.DoesNotContain("Billing:SubscriptionsEnabled", cut.Markup);
        Assert.DoesNotContain("!", cut.Markup);
        _billing.Verify(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _access.Verify(a => a.EnsureLoadedAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }
}
