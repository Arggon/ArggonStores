namespace ArggonStores.Shared.Cart;














public static class CartQuantityMath
{






    public static decimal ReservedQuantityFor(IEnumerable<CartItem> items, Guid productId, string unitType)
        => SumFor(items, productId, unitType, i => i.Weight ?? i.Quantity);







    public static decimal ReservedWeightFor(IEnumerable<CartItem> items, Guid productId, string unitType)
        => SumFor(items, productId, unitType, i => i.Weight ?? 0m);






    public static decimal SumQuantityFor(IEnumerable<CartItem> items, Guid productId, string unitType)
        => SumFor(items, productId, unitType, i => i.Quantity);






    public static decimal SaleQuantity(CartItem item)
        => Math.Max(0, item.UnitType == CartItem.UnitTypeWeight ? (item.Weight ?? 1m) : item.Quantity);








    private static decimal SumFor(
        IEnumerable<CartItem> items, Guid productId, string unitType, Func<CartItem, decimal> amount)
        => SaturatingMath.Sum(items
            .Where(i => i.ProductId == productId && i.UnitType == unitType)
            .Select(amount));
}
