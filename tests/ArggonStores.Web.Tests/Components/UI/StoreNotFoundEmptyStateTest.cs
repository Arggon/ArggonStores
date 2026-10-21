namespace ArggonStores.Web.Tests.Components.UI;

// task-issue-5: StoreNotFoundEmptyState is the single home for the unknown-store
// copy previously duplicated as EmptyState literals in Storefront.razor and
// Marketplace/StoreDetail.razor. These assertions pin that copy so a drift in one
// consumer cannot go unnoticed (both pages' not-found tests also assert the same
// strings through their rendered markup).
public class StoreNotFoundEmptyStateTest : BunitContext
{
    [Fact]
    public void Render_ShowsSharedStoreNotFoundCopy()
    {
        var cut = Render<StoreNotFoundEmptyState>();

        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Contains("La tienda que buscas no existe o no está disponible.", cut.Markup);
    }
}
