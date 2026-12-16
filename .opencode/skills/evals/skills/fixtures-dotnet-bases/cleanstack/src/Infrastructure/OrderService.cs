using System.Diagnostics;
using Clean.Domain;
using Clean.Shared;
using Microsoft.EntityFrameworkCore;

namespace Clean.Infrastructure;

public class OrderService
{
    private static readonly ActivitySource OrdersActivity = new("Clean.Orders");
    private readonly CleanDbContext _db;

    public OrderService(CleanDbContext db)
    {
        _db = db;
    }

    public async Task<Guid> CreateOrderAsync(OrderCreateRequest request, CancellationToken ct)
    {
        using var activity = OrdersActivity.StartActivity("orders.create");
        var strategy = _db.Database.CreateExecutionStrategy();
        var orderId = Guid.Empty;
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            var order = new Order
            {
                Id = Guid.NewGuid(),
                CustomerName = request.CustomerName,
                Total = request.Lines.Sum(l => l.Quantity * l.UnitPrice)
            };
            _db.Orders.Add(order);
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException conflict)
            {
                foreach (var entry in conflict.Entries)
                {
                    var databaseValues = await entry.GetDatabaseValuesAsync(ct);
                    if (databaseValues is not null)
                    {
                        entry.OriginalValues.SetValues(databaseValues);
                    }
                }
                await _db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
            orderId = order.Id;
        });
        return orderId;
    }
}
