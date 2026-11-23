namespace ArggonStores.Web.Services;









public sealed record StorefrontRemovedLineSnapshot(
    Guid ProductId,
    string ProductName,
    decimal Quantity,
    string UnitType,
    decimal UnitPrice,
    decimal TaxRate);
