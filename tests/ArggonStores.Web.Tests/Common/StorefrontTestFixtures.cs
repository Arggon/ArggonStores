using AngleSharp.Dom;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Shared, stateless builders for storefront bUnit tests.
/// Each method creates fresh instances per call; no static mutable state,
/// so xUnit parallel execution stays safe. The caller owns the returned objects.
/// </summary>
public static class StorefrontTestFixtures
{
    public static StorefrontProductDto MakeProduct(Guid? id = null, string name = "Manzanas", decimal price = 2.5m, bool inStock = true, decimal availableStock = 50, string unitType = "Unit", decimal taxRate = 0.13m)
    {
        return new StorefrontProductDto
        {
            Id = id ?? Guid.NewGuid(),
            Name = name,
            Barcode = "123456",
            Price = price,
            TaxRate = taxRate,
            UnitType = unitType,
            CategoryName = "Frutas",
            InStock = inStock,
            AvailableStock = availableStock,
        };
    }

    public static CartItem MakeItem(Guid? id = null, string name = "Manzanas", decimal price = 10m,
        decimal quantity = 0.5m, string unitType = "Weight", decimal stock = 0)
    {
        return new CartItem
        {
            ProductId = id ?? Guid.NewGuid(),
            ProductName = name,
            UnitPrice = price,
            TaxRate = 0.13m,
            Quantity = quantity,
            UnitType = unitType,
            Stock = stock
        };
    }

    public static StorefrontCategoryDto MakeCategory(string name, Guid? id = null) =>
        new() { Id = id ?? Guid.NewGuid(), Name = name };

    /// <summary>
    /// Enters a weight value into the storefront weight input
    /// (<c>#storefront-weight-input</c>). Generic over the component type so the
    /// same helper works on the isolated <c>StorefrontWeightModal</c> and on the
    /// full <c>Storefront</c> page, which render the same input id (bUnit 2.x
    /// exposes no public common rendered-fragment/base type).
    /// </summary>
    public static void EnterWeight<T>(IRenderedComponent<T> cut, string weight)
        where T : IComponent =>
        cut.Find("#storefront-weight-input").Change(weight);

    /// <summary>
    /// Creates a fresh <see cref="IStorefrontCartState"/> mock bound to a caller-owned
    /// tracked item list with computed totals.
    /// Invariant: the caller owns <paramref name="tracked"/> (per-test instance, never
    /// static); each call returns a new <c>Mock</c> so parallel xUnit collections stay
    /// isolated. Totals are computed live via lambda over the list:
    /// SubTotal = Sum(UnitPrice*Quantity), TaxTotal = Sum(UnitPrice*Quantity*TaxRate),
    /// Total = SubTotal + TaxTotal. When <paramref name="withUpdateSemantics"/> is true,
    /// UpdateQuantity mirrors the real state (absolute set; &lt;= 0 removes the line)
    /// and raises OnChange. Pass false when the test needs custom UpdateQuantity
    /// semantics (e.g. clearing per-line sync errors) and set it up locally instead.
    /// </summary>
    /// <summary>
    /// Locates the aside cart checkout trigger by its label text (task-issue-19):
    /// the "Finalizar Compra" text predicate was duplicated across cart/checkout tests.
    /// Scoped to <c>aside button</c> so other page buttons never match.
    /// </summary>
    public static IElement CheckoutButton<T>(IRenderedComponent<T> cut)
        where T : IComponent =>
        cut.FindAll("aside button")
            .Single(b => b.TextContent.Contains("Finalizar Compra"));

    /// <summary>
    /// Clicks the storefront checkout trigger ("Finalizar Compra") by label text,
    /// shared by the payment-redirect/focus/session tests (task-issue-19).
    /// </summary>
    public static void ClickCheckoutButton<T>(IRenderedComponent<T> cut)
        where T : IComponent =>
        cut.FindAll("button")
            .First(b => b.TextContent.Contains("Finalizar Compra"))
            .Click();

    public static Mock<IStorefrontCartState> CreateCartState(List<CartItem> tracked, bool withUpdateSemantics = true)
    {
        var cartState = new Mock<IStorefrontCartState>();
        cartState.Setup(c => c.Items).Returns(() => tracked.AsReadOnly());
        cartState.Setup(c => c.GetSubTotal()).Returns(() => tracked.Sum(i => i.UnitPrice * i.Quantity));
        cartState.Setup(c => c.GetTaxTotal()).Returns(() => tracked.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));
        cartState.Setup(c => c.GetTotal()).Returns(() =>
            tracked.Sum(i => i.UnitPrice * i.Quantity) +
            tracked.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));

        if (withUpdateSemantics)
        {
            // Mirror the real StorefrontCartState semantics: absolute set; <= 0 removes the line.
            cartState.Setup(c => c.UpdateQuantity(It.IsAny<Guid>(), It.IsAny<decimal>()))
                .Callback<Guid, decimal>((productId, quantity) =>
                {
                    var item = tracked.FirstOrDefault(i => i.ProductId == productId);
                    if (item is null)
                        return;
                    if (quantity <= 0)
                        tracked.Remove(item);
                    else
                        item.Quantity = quantity;
                    cartState.Raise(c => c.OnChange += null);
                })
                .Returns(Task.CompletedTask);
        }

        return cartState;
    }
}
