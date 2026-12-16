using Gap.Domain;
using Microsoft.EntityFrameworkCore;

namespace Gap.Infrastructure;

public class OrderService
{
    private readonly GapDbContext _db;

    public OrderService(GapDbContext db)
    {
        _db = db;
    }

    public async Task<Guid> CreateOrderAsync(OrderCreateRequest request, CancellationToken ct)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var order = new Order
        {
            Id = Guid.NewGuid(),
            CustomerName = request.CustomerName,
            Total = request.Lines.Sum(l => l.Quantity * l.UnitPrice)
        };
        _db.Orders.Add(order);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return order.Id;
    }
}
