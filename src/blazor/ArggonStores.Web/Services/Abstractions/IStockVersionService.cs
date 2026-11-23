namespace ArggonStores.Web.Services.Abstractions;






public interface IStockVersionService
{

    Task<string> GetAsync(Guid? storeId, CancellationToken ct = default);


    void Invalidate(Guid? storeId);
}
