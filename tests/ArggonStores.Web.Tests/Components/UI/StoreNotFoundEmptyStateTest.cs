namespace ArggonStores.Web.Tests.Components.UI;






public class StoreNotFoundEmptyStateTest : BunitContext
{
    [Fact]
    public void Render_ShowsSharedStoreNotFoundCopy()
    {
        var cut = Render<StoreNotFoundEmptyState>();

        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Contains("Tienda no encontrada", cut.Markup);
        Assert.Contains("La tienda que buscás no existe o no está disponible.", cut.Markup);
    }
}
