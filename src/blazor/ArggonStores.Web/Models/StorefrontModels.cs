using ArggonStores.Shared;

namespace ArggonStores.Web.Models;

public class StoreCartLine
{
    public StorefrontProductDto Product { get; set; } = new();
    public decimal Quantity { get; set; }
}
