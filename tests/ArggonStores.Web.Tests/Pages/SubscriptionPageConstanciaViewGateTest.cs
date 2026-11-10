using ArggonStores.Web.Tests.Common;
using System.Net.Http;
using ArggonStores.Shared.Billing;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>#1207: constancia section hidden unless ConstanciaViewEnabled.</summary>
public class SubscriptionPageConstanciaViewGateTest : BunitContext
{
    private readonly Mock<ISubscriptionBillingClient> _billing = new();
    private readonly Mock<IStoreAccessState> _access = new();

    public SubscriptionPageConstanciaViewGateTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _access.SetupGet(a => a.Loaded).Returns(true);
        _access.SetupGet(a => a.SubscriptionsEnabled).Returns(true);
        _access.Setup(a => a.EnsureLoadedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Services.AddSingleton(_billing.Object);
        Services.AddSingleton(_access.Object);
        Services.AddReceptorBillingFakes();
    }

    private void Setup(bool constanciaViewEnabled, IReadOnlyList<SubscriptionConstanciaSummaryDto>? rows = null)
    {
        _billing.Setup(b => b.GetPublishedCatalogAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicBillingCatalogDto
            {
                SubscriptionsEnabled = true,
                SelfServiceCancelEnabled = false,
                ConstanciaViewEnabled = constanciaViewEnabled,
                Plans = Array.Empty<SubscriptionPlanDto>(),
            });
        _billing.Setup(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreSubscriptionDto
            {
                StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
                Status = "Active",
                PlanCode = "B0",
                PlanDisplayName = "Emprendedor",
                PlanAmountArs = 19999m,
                TrialStartedAt = DateTime.UtcNow.AddDays(-100),
                TrialEndsAt = DateTime.UtcNow.AddDays(-10),
                HasPaymentMethod = true,
            });
        _billing.Setup(b => b.ListConstanciasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows ?? Array.Empty<SubscriptionConstanciaSummaryDto>());
    }

    [Fact]
    public void Hides_ConstanciaSection_WhenFlagOff()
    {
        Setup(constanciaViewEnabled: false);
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Estado de la suscripción", cut.Markup));
        Assert.DoesNotContain("Tus constancias", cut.Markup);
        Assert.DoesNotContain("data-testid=\"constancias-section\"", cut.Markup);
        _billing.Verify(b => b.ListConstanciasAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Shows_EmptyConstanciaSection_WhenFlagOn()
    {
        Setup(constanciaViewEnabled: true);
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Tus constancias", cut.Markup));
        Assert.Contains("Todavía no hay constancias para tu tienda.", cut.Markup);
        Assert.Contains("Acá podés ver y descargar las constancias", cut.Markup);
    }

    [Fact]
    public void Shows_ConstanciaRows_WhenFlagOn()
    {
        Setup(constanciaViewEnabled: true, rows: new[]
        {
            new SubscriptionConstanciaSummaryDto
            {
                Id = Guid.Parse("bbbbbbbb-cccc-dddd-eeee-ffffffffffff"),
                Kind = "Baja",
                TramiteId = "BAJA-20261105-xyz",
                RequestedAt = DateTime.UtcNow.AddHours(-1),
                CreatedAt = DateTime.UtcNow.AddHours(-1),
            },
        });
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("BAJA-20261105-xyz", cut.Markup));
        Assert.Contains("Descargar", cut.Markup);
        Assert.Contains(cut.FindAll("button"), b => b.TextContent.Trim() == "Ver");
    }

    [Fact]
    public void ListFailure_ShowsErrorAlert_NotEmptyCopy()
    {
        Setup(constanciaViewEnabled: true);
        _billing.Setup(b => b.ListConstanciasAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("boom"));
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("data-testid=\"constancias-error\"", cut.Markup));
        Assert.Contains("No se pudieron cargar las constancias", cut.Markup);
        Assert.DoesNotContain("Todavía no hay constancias para tu tienda.", cut.Markup);
        Assert.Contains("role=\"alert\"", cut.Markup);
    }

    [Fact]
    public void RowActions_StackOnNarrow_AndUseFocusVisibleRing()
    {
        Setup(constanciaViewEnabled: true, rows: new[]
        {
            new SubscriptionConstanciaSummaryDto
            {
                Id = Guid.Parse("bbbbbbbb-cccc-dddd-eeee-ffffffffffff"),
                Kind = "Baja",
                TramiteId = "BAJA-20261105-xyz",
                RequestedAt = DateTime.UtcNow.AddHours(-1),
                CreatedAt = DateTime.UtcNow.AddHours(-1),
            },
        });
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("BAJA-20261105-xyz", cut.Markup));
        Assert.Contains("flex flex-col sm:flex-row flex-wrap gap-2 w-full min-w-0 sm:w-auto", cut.Markup);
        Assert.DoesNotContain("flex flex-wrap gap-2 shrink-0", cut.Markup);
        Assert.Contains("focus-visible:ring-primary", cut.Markup);
        Assert.Contains("aria-busy=", cut.Markup);
    }
}
