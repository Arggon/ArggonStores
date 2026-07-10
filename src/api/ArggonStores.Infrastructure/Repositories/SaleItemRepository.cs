using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;

namespace ArggonStores.Infrastructure.Repositories;

public class SaleItemRepository : Repository<SaleItem>, ISaleItemRepository
{
    public SaleItemRepository(PosDbContext context) : base(context)
    {
    }
}
