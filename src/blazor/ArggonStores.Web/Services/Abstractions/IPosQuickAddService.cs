namespace ArggonStores.Web.Services.Abstractions;





public interface IPosQuickAddService
{








    event Action? OutOfStockRefused;


    Task AddByIndexAsync(int index);

    Task SelectPreviousAsync();

    Task SelectNextAsync();

    Task RemoveSelectedAsync();
}
