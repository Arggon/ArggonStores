using AngleSharp.Dom;
using Bunit;
using Moq;

namespace ArggonStores.Web.Tests.Common;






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








    public static StorefrontProductDto MakeProduct(string name) =>
        MakeProduct(null, name);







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








    public static StorefrontCategoryDto MakeCategory(Guid? id = null, string name = "Frutas") =>
        new() { Id = id ?? Guid.NewGuid(), Name = name };








    public static void EnterWeight<T>(IRenderedComponent<T> cut, string weight)
        where T : IComponent =>
        cut.Find(WeightInputSelector).Change(weight);







    public static IElement CheckoutButton<T>(IRenderedComponent<T> cut)
        where T : IComponent =>
        cut.Find(CheckoutButtonSelector);





    public static void ClickCheckoutButton<T>(IRenderedComponent<T> cut)
        where T : IComponent =>
        cut.Find(CheckoutButtonSelector).Click();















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


        cartState.Setup(c => c.AreTaxesEnabled).Returns(true);
        cartState.Setup(c => c.GetEffectiveLineAmount(It.IsAny<CartItem>()))
            .Returns<CartItem>(item => item.UnitPrice * item.Quantity * (1 + item.TaxRate));

        if (options.HasFlag(CartStateMockOptions.UpdateQuantitySemantics))
        {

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







[Flags]
public enum CartStateMockOptions
{

    None = 0,


    UpdateQuantitySemantics = 1 << 0,


    RemoveItemSemantics = 1 << 1,


    AddItemSemantics = 1 << 2,


    Default = UpdateQuantitySemantics | RemoveItemSemantics | AddItemSemantics
}
