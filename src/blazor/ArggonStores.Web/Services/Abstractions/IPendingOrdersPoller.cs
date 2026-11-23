using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;





public interface IPendingOrdersPoller : IAsyncDisposable
{

    event Action? OrdersChanged;


    IReadOnlyList<EcommerceOrderDto> GetPending();


    Task<bool> RefreshAsync();


    void Start();


    void Stop();
}
