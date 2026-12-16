namespace Clean.Shared;

public record OrderCreateRequest(Guid StoreId, string CustomerName, IReadOnlyList<OrderLine> Lines);

public record OrderLine(Guid ProductId, int Quantity, decimal UnitPrice);
