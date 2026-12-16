namespace ArggonStores.Shared.Inventory;
public sealed record LowStockAlertResponse(Guid Id, Guid StoreId, Guid ProductId, decimal Stock, int MinStock);
public sealed record CreateLowStockAlertRequest(Guid ProductId, string Note);
