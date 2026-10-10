using AngleSharp.Dom;
using Bunit;
using Moq;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Shared, stateless builders for storefront bUnit tests.
/// Each method creates fresh instances per call; no static mutable state,
/// so xUnit parallel execution stays safe. The caller owns the returned objects.
/// </summary>
public static class StorefrontTestFixtures
{
    private const string WeightInputSelector = "#storefront-weight-input";
    private const string CheckoutButtonSelector = "[data-testid='checkout-open']";

    public static StorefrontProductDto MakeProduct(Guid? id = null, string name = "Manzanas", decimal price = 2.5m, bool inStock = true, decimal availableStock = 50, string unitType = CartItem.UnitTypeUnit, decimal taxRate = 0.13m)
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

    /// <summary>
    /// Name-only convenience overload — the common "make me a product called X"
    /// shape the consolidated test classes used (task-issue-36). Keeps positional
    /// <c>MakeProduct("Manzanas")</c> call sites compiling against the
    /// <c>Guid? id</c>-leading full overload. Delegates positionally: a named
    /// <c>name:</c> delegation would re-resolve to this same overload.
    /// </summary>
    public static StorefrontProductDto MakeProduct(string name) =>
        MakeProduct(null, name);

    /// <summary>
    /// Storefront cart-state test builder (consolidated from
    /// StorefrontCartStateTest / StorefrontCartSyncStatusTest, task-issue-36):
    /// POS-style defaults (price 10, IVA 21%, stock 100) and no CategoryName,
    /// unlike <see cref="MakeProduct(Guid?, string, decimal, bool, decimal, string, decimal)"/>.
    /// </summary>
    public static StorefrontProductDto MakeStorefrontProduct(
        Guid? id = null,
        string name = "Test Product",
        string unitType = CartItem.UnitTypeUnit,
        decimal price = 10m,
        decimal taxRate = 0.21m,
        decimal stock = 100m,
        bool inStock = true)
    {
        return new StorefrontProductDto
        {
            Id = id ?? Guid.NewGuid(),
            Name = name,
            Barcode = "123456",
            Price = price,
            TaxRate = taxRate,
            UnitType = unitType,
            AvailableStock = stock,
            InStock = inStock
        };
    }

    public static CartItem MakeItem(Guid? id = null, string name = "Manzanas", decimal price = 10m,
        decimal quantity = 0.5m, string unitType = CartItem.UnitTypeWeight, decimal stock = 0, decimal taxRate = 0.13m)
    {
        return new CartItem
        {
            ProductId = id ?? Guid.NewGuid(),
            ProductName = name,
            UnitPrice = price,
            TaxRate = taxRate,
            Quantity = quantity,
            UnitType = unitType,
            Stock = stock
        };
    }

    /// <summary>
    /// POS cart-line builder (consolidated from CartTest, CheckoutPanelTest,
    /// CartItemsGridTest, CheckoutFacadeTest and PosAddItemModalTest,
    /// task-issue-36): mirrors the legacy local builders exactly — weight lines
    /// take quantity 1 with a <c>Weight</c> value (defaulting to 1 kg), compute
    /// <c>LineTotal</c> from the effective quantity, default IVA 21% and stock 100.
    /// <paramref name="lineTotal"/> overrides the computed value only where a
    /// legacy builder pinned it independent of weight (CheckoutFacadeTest).
    /// </summary>
    public static CartItem MakePosItem(
        Guid? id = null,
        string name = "Test Product",
        string unitType = CartItem.UnitTypeUnit,
        decimal price = 10m,
        decimal qty = 1,
        decimal? weight = null,
        decimal stock = 100m,
        decimal taxRate = 0.21m,
        string? barcode = "123456",
        decimal? lineTotal = null)
    {
        var effectiveWeight = unitType == CartItem.UnitTypeWeight ? (weight ?? 1m) : (decimal?)null;
        return new CartItem
        {
            ProductId = id ?? Guid.NewGuid(),
            ProductName = name,
            UnitType = unitType,
            UnitPrice = price,
            Quantity = unitType == CartItem.UnitTypeWeight ? 1 : qty,
            Weight = effectiveWeight,
            LineTotal = lineTotal ?? price * (effectiveWeight ?? qty),
            Barcode = barcode,
            TaxRate = taxRate,
            Stock = stock,
        };
    }

    /// <summary>
    /// (<c>Guid? id</c>, <c>string name</c>) order aligned with
    /// <see cref="MakeProduct(Guid?, string, decimal, bool, decimal, string, decimal)"/>
    /// and <see cref="MakeItem(Guid?, string, decimal, decimal, string, decimal, decimal)"/>
    /// (task-issue-35). The <c>"Frutas"</c> default mirrors MakeProduct's
    /// CategoryName so name-only call sites keep compiling positionally-free.
    /// </summary>
    public static StorefrontCategoryDto MakeCategory(Guid? id = null, string name = "Frutas") =>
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
        cut.Find(WeightInputSelector).Change(weight);

    /// <summary>
    /// Locates the aside cart checkout trigger by its stable test id
    /// <c>checkout-open</c> (task-issue-62): the "Finalizar Compra" text
    /// predicate duplicated across cart/checkout tests (task-issue-19) broke
    /// whenever the label copy changed.
    /// </summary>
    public static IElement CheckoutButton<T>(IRenderedComponent<T> cut)
        where T : IComponent =>
        cut.Find(CheckoutButtonSelector);

    /// <summary>
    /// Clicks the storefront checkout trigger (<c>checkout-open</c>), shared by
    /// the payment-redirect/focus/session tests (task-issue-19).
    /// </summary>
    public static void ClickCheckoutButton<T>(IRenderedComponent<T> cut)
        where T : IComponent =>
        cut.Find(CheckoutButtonSelector).Click();

    /// <summary>
    /// Creates a fresh <see cref="IStorefrontCartState"/> mock bound to a caller-owned
    /// tracked item list with computed totals.
    /// Invariant: the caller owns <paramref name="tracked"/> (per-test instance, never
    /// static); each call returns a new <c>Mock</c> so parallel xUnit collections stay
    /// isolated. Totals are computed live via lambda over the list:
    /// SubTotal = Sum(UnitPrice*Quantity), TaxTotal = Sum(UnitPrice*Quantity*TaxRate),
    /// Total = SubTotal + TaxTotal. <paramref name="options"/> selects which real-state
    /// mutation semantics are mirrored (see <see cref="CartStateMockOptions"/>);
    /// <paramref name="onLineRemoved"/> runs inside the mirrored RemoveItem after the
    /// line leaves the list and before OnChange is raised — e.g. clearing per-line
    /// error bookkeeping (StorefrontCartSyncErrorTest). Tests needing fully custom
    /// semantics pass <see cref="CartStateMockOptions.None"/> and set up locally.
    /// </summary>
    public static Mock<IStorefrontCartState> CreateCartState(
        List<CartItem> tracked,
        CartStateMockOptions options = CartStateMockOptions.Default,
        Action<Guid>? onLineRemoved = null)
    {
        var cartState = new Mock<IStorefrontCartState>();
        decimal SubTotal() => tracked.Sum(i => i.UnitPrice * i.Quantity);
        decimal TaxTotal() => tracked.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate);
        cartState.Setup(c => c.Items).Returns(() => tracked.AsReadOnly());
        cartState.Setup(c => c.GetSubTotal()).Returns(SubTotal);
        cartState.Setup(c => c.GetTaxTotal()).Returns(TaxTotal);
        cartState.Setup(c => c.GetTotal()).Returns(() => SubTotal() + TaxTotal());
        // Default regime mirrors the production defaults (taxes on,
        // task-flag-disable-taxes); flag-off rendering has dedicated tests.
        cartState.Setup(c => c.AreTaxesEnabled).Returns(true);
        cartState.Setup(c => c.GetEffectiveLineAmount(It.IsAny<CartItem>()))
            .Returns<CartItem>(item => item.UnitPrice * item.Quantity * (1 + item.TaxRate));

        if (options.HasFlag(CartStateMockOptions.UpdateQuantitySemantics))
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

        if (options.HasFlag(CartStateMockOptions.RemoveItemSemantics))
        {
            // Mirror the real state: drop the line, run the optional caller hook
            // (per-removal bookkeeping), then announce via OnChange.
            cartState.Setup(c => c.RemoveItem(It.IsAny<Guid>()))
                .Callback<Guid>(productId =>
                {
                    var item = tracked.FirstOrDefault(i => i.ProductId == productId);
                    if (item is null)
                        return;
                    tracked.Remove(item);
                    onLineRemoved?.Invoke(productId);
                    cartState.Raise(c => c.OnChange += null);
                })
                .Returns(Task.CompletedTask);
        }

        if (options.HasFlag(CartStateMockOptions.AddItemSemantics))
        {
            // Mirror the real state's owned stock gate (spec storefront-cart-quantity-115):
            // the mock's adds succeed and merge like StorefrontCartState.AddItem, reporting
            // the typed outcome the components render. Refusal tests re-setup the specific
            // overload to return OutOfStock without mutating the tracked list.
            cartState.Setup(c => c.AddItem(It.IsAny<StorefrontProductDto>()))
                .Callback<StorefrontProductDto>(p =>
                {
                    var step = CartItem.QuantityGridFor(p.UnitType);
                    var existing = tracked.FirstOrDefault(i => i.ProductId == p.Id);
                    if (existing is not null)
                        existing.Quantity += step;
                    else
                        tracked.Add(new CartItem
                        {
                            ProductId = p.Id,
                            ProductName = p.Name,
                            UnitPrice = p.Price,
                            TaxRate = p.TaxRate,
                            Quantity = step,
                            UnitType = p.UnitType
                        });
                    cartState.Raise(c => c.OnChange += null);
                })
                .Returns(Task.FromResult(CartAddOutcome.Added));

            cartState.Setup(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()))
                .Callback<StorefrontProductDto, decimal>((p, quantity) =>
                {
                    var existing = tracked.FirstOrDefault(i => i.ProductId == p.Id);
                    if (existing is not null)
                        existing.Quantity += quantity;
                    else
                        tracked.Add(new CartItem
                        {
                            ProductId = p.Id,
                            ProductName = p.Name,
                            UnitPrice = p.Price,
                            TaxRate = p.TaxRate,
                            Quantity = quantity,
                            UnitType = p.UnitType
                        });
                    cartState.Raise(c => c.OnChange += null);
                })
                .Returns(Task.FromResult(CartAddOutcome.Added));
        }

        return cartState;
    }
}

/// <summary>
/// Which real <c>StorefrontCartState</c> behaviors <see cref="StorefrontTestFixtures.CreateCartState"/>
/// mirrors on the mock. Flags so tests opt out per behavior instead of a bool
/// bifurcating construction (task-issue-35: a third mode — RemoveItem with a
/// post-removal hook — made the old <c>withUpdateSemantics</c> flag insufficient).
/// </summary>
[Flags]
public enum CartStateMockOptions
{
    /// <summary>Bare mock: Items plus live-computed totals only; mutations stay plain stubs.</summary>
    None = 0,

    /// <summary>UpdateQuantity mirrors the real state (absolute set; &lt;= 0 removes the line) and raises OnChange.</summary>
    UpdateQuantitySemantics = 1 << 0,

    /// <summary>RemoveItem removes the line from the tracked list and raises OnChange.</summary>
    RemoveItemSemantics = 1 << 1,

    /// <summary>AddItem creates/merges the tracked line, raises OnChange and reports <see cref="ArggonStores.Web.Services.Abstractions.CartAddOutcome.Added"/>.</summary>
    AddItemSemantics = 1 << 2,

    /// <summary>Mirrors the real StorefrontCartState mutation semantics (UpdateQuantity + RemoveItem + AddItem).</summary>
    Default = UpdateQuantitySemantics | RemoveItemSemantics | AddItemSemantics
}
