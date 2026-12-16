using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Auth;

public class CustomerAccountService
{
    public async Task<CustomerDataExportDto> ExportDataAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var orders = await _orderRepository.GetByCustomerForExportAsync(customerId, cancellationToken);

        var storeIds = orders.Select(o => o.StoreId).Distinct();
        var storesById = new Dictionary<Guid, Store>();
        foreach (var storeId in storeIds)
        {
            var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
            if (store is not null)
            {
                storesById[storeId] = store;
            }
        }

        return new CustomerDataExportDto
        {
            Orders = orders.Select(o => new CustomerDataExportOrderDto
            {
                OrderId = o.Id,
                StoreName = storesById.TryGetValue(o.StoreId, out var store) ? store.Name : string.Empty,
                Status = o.Status.ToString(),
                TaxTotal = o.TaxTotal,
                Total = o.Total
            }).ToList()
        };
    }
}
