using ArggonStores.Application.Billing.Constancia;

namespace ArggonStores.Tests.Billing.Constancia;







public class MiSuscripcionDeepLinkTests
{
    private const string SpaSubscriptionRoute = "/inventory/subscription";

    [Fact]
    public void DefaultMiSuscripcionPath_IsTheSpaSubscriptionRoute()
    {
        Assert.Equal(SpaSubscriptionRoute, AcuseEmailTemplates.DefaultMiSuscripcionPath);
    }
}
