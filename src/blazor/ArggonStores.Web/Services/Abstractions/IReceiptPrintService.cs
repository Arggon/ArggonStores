using ArggonStores.Shared;

namespace ArggonStores.Web.Services.Abstractions;

public interface IReceiptPrintService
{
    Task PrintThermalAsync(SaleResponse sale, StoreDto store);
    bool CanPrintThermally();
}
