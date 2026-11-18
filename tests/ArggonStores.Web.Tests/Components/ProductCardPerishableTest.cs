using ArggonStores.Shared.Products;
using ArggonStores.Web.Components;
using Bunit;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Perishable exemption notice on the storefront product card (#consumer gates):
/// renders only for Perishable products and states the Disp. 954/2025 art. 3.d basis.
/// </summary>
public class ProductCardPerishableTest : BunitContext
{
    private static StorefrontProductDto Product(bool perishable) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Yogur",
        Price = 1.5m,
        TaxRate = 0.13m,
        UnitType = "Unit",
        AvailableStock = 10,
        InStock = true,
        Perishable = perishable
    };

    private Action<ComponentParameterCollectionBuilder<ProductCard>> Params(StorefrontProductDto product) => p =>
    {
        p.Add(x => x.Product, product);
        p.Add(x => x.OnAddToCart, _ => { });
        p.Add(x => x.CurrencySymbol, "$");
    };

    [Fact]
    public void PerishableProduct_ShowsExemptionNotice()
    {
        var product = Product(perishable: true);
        var cut = Render<ProductCard>(Params(product));

        Assert.NotNull(cut.Find($"[data-testid='storefront-perishable-{product.Id}']"));
        Assert.Contains("no aplica el derecho de arrepentimiento", cut.Markup);
        Assert.Contains("Disp. 954/2025 art. 3.d", cut.Markup);
    }

    [Fact]
    public void NonPerishableProduct_HidesExemptionNotice()
    {
        var product = Product(perishable: false);
        var cut = Render<ProductCard>(Params(product));

        Assert.Empty(cut.FindAll("[data-testid^='storefront-perishable-']"));
        Assert.DoesNotContain("arrepentimiento", cut.Markup);
    }
}
