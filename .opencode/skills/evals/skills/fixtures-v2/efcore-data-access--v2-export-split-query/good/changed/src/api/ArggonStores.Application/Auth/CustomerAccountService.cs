using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Auth;

public class CustomerAccountService
{
    public async Task<CustomerDataExportDto> ExportDataAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var orders = await _orderRepository.GetByCustomerForExportAsync(customerId, cancellationToken);

        var storeIds = orders.Select(o => o.StoreId).Distinct().ToList();
        var stores = await _storeRepository.GetByStoreIdsAsync(storeIds, cancellationToken);
        var storesById = stores.ToDictionary(s => s.Id);

        return new CustomerDataExportDto
        {
            Orders = orders.Select(o => new CustomerDataExportOrderDto
            {
                OrderId = o.Id,
                StoreName = storesById.TryGetValue(o.StoreId, out var store) ? store.Name : string.Empty,
                Status = o.Status.ToString(),
                TaxTotal = o.TaxTotal,
                Total = o.Total,
                Items = o.Items.Select(i => new CustomerDataExportOrderItemDto { ProductName = i.ProductName }).ToList()
            }).ToList()
        };
    }
}
