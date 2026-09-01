using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public class StorefrontCartState : CartStateBase<CartItem>, IStorefrontCartState
{
    private readonly IStorefrontService _storefrontService;
    private string _subdomain = string.Empty;
    private Guid? _currentCartId;
    private const string StorageKeyPrefix = "storefront_cart_";

    /// <summary>Server-side cart identifier, if one has been synced.</summary>
    public Guid? CurrentCartId => _currentCartId;

    /// <summary>Clears the server cart identity after a successful order or reset.</summary>
    public void ClearServerCartId() => _currentCartId = null;

    public StorefrontCartState(IJSRuntime jsRuntime, IStorefrontService storefrontService)
        : base(jsRuntime)
    {
        _storefrontService = storefrontService;
    }

    public void SetSubdomain(string subdomain) => _subdomain = subdomain;

    private string StorageKey => $"{StorageKeyPrefix}{_subdomain}";

    public override async Task InitializeAsync()
    {
        try
        {
            var stored = await LocalStorage.GetItemAsStringAsync(JsRuntime, StorageKey);
            if (!string.IsNullOrEmpty(stored))
            {
                var data = JsonSerializer.Deserialize<StorefrontCartData>(stored);
                if (data != null)
                {
                    foreach (var item in data.Items)
                    {
                        if (!Guid.TryParse(item.ProductId, out var productGuid))
                            continue;

                        MutableItems.Add(new CartItem
                        {
                            ProductId = productGuid,
                            ProductName = item.ProductName ?? string.Empty,
                            Barcode = item.Barcode,
                            UnitType = item.UnitType ?? CartItem.UnitTypeUnit,
                            UnitPrice = item.UnitPrice ?? 0,
                            TaxRate = item.TaxRate ?? 0,
                            Quantity = (int)item.Quantity
                        });
                    }
                    NotifyStateChanged();
                }
            }
        }
        catch
        {
        }
    }

    public async Task AddItem(StorefrontProductDto product)
    {
        if (!product.InStock)
            return;

        var step = product.UnitType == "Weight" ? 0.5m : 1m;
        var existingIndex = MutableItems.FindIndex(i => i.ProductId == product.Id);

        if (existingIndex >= 0)
        {
            var existing = MutableItems[existingIndex];
            existing.Quantity = (int)(existing.Quantity + step);
        }
        else
        {
            MutableItems.Add(new CartItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Barcode = product.Barcode,
                UnitType = product.UnitType,
                UnitPrice = product.Price,
                TaxRate = product.TaxRate,
                Quantity = (int)step,
                Stock = product.AvailableStock
            });
        }

        await PersistAsync();
        await SyncCartWithServer();
        NotifyStateChanged();
    }

    public async Task RemoveItem(Guid productId)
    {
        var existingIndex = MutableItems.FindIndex(i => i.ProductId == productId);
        if (existingIndex >= 0)
        {
            MutableItems.RemoveAt(existingIndex);
            await PersistAsync();
            await SyncCartWithServer();
            NotifyStateChanged();
        }
    }

    public async Task UpdateQuantity(Guid productId, decimal quantity)
    {
        if (quantity <= 0)
        {
            await RemoveItem(productId);
            return;
        }

        var existingIndex = MutableItems.FindIndex(i => i.ProductId == productId);
        if (existingIndex >= 0)
        {
            var item = MutableItems[existingIndex];
            item.Quantity = (int)quantity;
            await PersistAsync();
            await SyncCartWithServer();
            NotifyStateChanged();
        }
    }

    public async Task ClearCart()
    {
        MutableItems.Clear();
        await PersistAsync();
        await SyncCartWithServer();
        NotifyStateChanged();
    }

    public decimal GetSubTotal() =>
        RoundMoney(MutableItems.Sum(i => i.UnitPrice * i.Quantity));

    public decimal GetTaxTotal() =>
        RoundMoney(MutableItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));

    public decimal GetTotal() => RoundMoney(GetSubTotal() + GetTaxTotal());

    public async Task SyncCartWithServer()
    {
        await PersistAsync();

        if (MutableItems.Count == 0)
        {
            if (!_currentCartId.HasValue)
                return;

            try
            {
                await _storefrontService.DeleteCartAsync(_currentCartId.Value, _subdomain);
                _currentCartId = null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error clearing cart: {ex.Message}");
            }

            return;
        }

        try
        {
            var request = new CreateOrUpdateCartRequest
            {
                CartId = _currentCartId,
                Items = MutableItems.Select(i => new CartLineRequest
                {
                    ProductId = i.ProductId,
                    Quantity = i.Quantity
                }).ToList()
            };

            var cart = await _storefrontService.CreateOrUpdateCartAsync(request, _subdomain);
            _currentCartId = cart.Id;
            await PersistAsync();
        }
        catch (ApiException ex) when (_currentCartId.HasValue && ex.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
        {
            Console.WriteLine($"Server cart {_currentCartId} not found, clearing and retrying.");
            _currentCartId = null;
            await SyncCartWithServer();
            return;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error syncing cart: {ex.Message}");
        }
    }

    protected override async Task PersistAsync()
    {
        if (string.IsNullOrEmpty(_subdomain))
            return;

        if (MutableItems.Count == 0)
        {
            await LocalStorage.RemoveItemAsync(JsRuntime, StorageKey);
            return;
        }

        var data = new StorefrontCartData
        {
            Items = MutableItems.Select(i => new StorefrontCartItemData
            {
                ProductId = i.ProductId.ToString(),
                ProductName = i.ProductName,
                Barcode = i.Barcode,
                UnitPrice = i.UnitPrice,
                TaxRate = i.TaxRate,
                UnitType = i.UnitType,
                Quantity = i.Quantity
            }).ToList()
        };

        await LocalStorage.SetItemAsync(JsRuntime, StorageKey, JsonSerializer.Serialize(data));
    }

    private static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private class StorefrontCartData
    {
        public List<StorefrontCartItemData> Items { get; set; } = new();
    }

    private class StorefrontCartItemData
    {
        public string ProductId { get; set; } = string.Empty;
        public string? ProductName { get; set; }
        public string? Barcode { get; set; }
        public decimal? UnitPrice { get; set; }
        public decimal? TaxRate { get; set; }
        public string? UnitType { get; set; }
        public decimal Quantity { get; set; }
    }
}
