using ArggonStores.Application.Billing.Constancia;

namespace ArggonStores.Tests.Billing.Constancia;

/// <summary>
/// task-billing-email-deeplink-public-base: the "Mi suscripción" link in acuse/constancia emails
/// must open a real SPA page. The route is declared by <c>@page "/inventory/subscription"</c> in
/// src/blazor/ArggonStores.Web/Pages/Subscription.razor; the expected value is hardcoded here
/// because this project does not reference the Blazor assembly.
/// </summary>
public class MiSuscripcionDeepLinkTests
{
    private const string SpaSubscriptionRoute = "/inventory/subscription";

    [Fact]
    public void DefaultMiSuscripcionPath_IsTheSpaSubscriptionRoute()
    {
        Assert.Equal(SpaSubscriptionRoute, AcuseEmailTemplates.DefaultMiSuscripcionPath);
    }
}
