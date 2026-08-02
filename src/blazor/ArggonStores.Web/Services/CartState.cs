using System.Text.Json;
using ArggonStores.Shared.Products;
using Microsoft.JSInterop;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class CartState : ICartState
{
    private readonly IJSInProcessRuntime _jsRuntime;
    private const string StorageKey = "pos_cart";
    private List<CartItem> _items = new();

    public IReadOnlyList<CartItem> Items => _items;
    public int SelectedIndex { get; set; } = -1;
    public event Action? OnChange;

    public CartState(IJSRuntime jsRuntime)
    {
        _jsRuntime = (IJSInProcessRuntime)jsRuntime;
    }

    public async Task InitializeAsync()
    {
        try
        {
            var stored = await LocalStorage.GetItemAsStringAsync(_jsRuntime, StorageKey);
            if (!string.IsNullOrEmpty(stored))
            {
                var items = JsonSerializer.Deserialize<List<CartItem>>(stored, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (items != null)
                {
                    _items = items;
                    NotifyStateChanged();
                }
            }
        }
        catch
        {
        }
    }

    public async Task AddItem(ProductDto product, decimal? weight = null, int quantity = 1)
    {
        var unitPrice = product.Price;

        if (product.UnitType == CartItem.UnitTypeUnit)
        {
            var existingIndex = _items.FindIndex(i => i.ProductId == product.Id && i.UnitType == CartItem.UnitTypeUnit);
            if (existingIndex >= 0)
            {
                var item = _items[existingIndex];
                item.Stock = product.Stock;
                var maxQuantity = Math.Max(item.Quantity, (int)Math.Floor(product.Stock));
                var newQuantity = Math.Min(item.Quantity + quantity, maxQuantity);
                item.Quantity = newQuantity;
                item.LineTotal = CalculateLineTotal(item.UnitPrice, newQuantity);
                await PersistAsync();
                NotifyStateChanged();
                return;
            }
        }
        else if (product.UnitType == "Weight")
        {
            var existingIndex = _items.FindIndex(i => i.ProductId == product.Id && i.UnitType == "Weight");
            if (existingIndex >= 0)
            {
                var item = _items[existingIndex];
                item.Stock = product.Stock;
                var newWeight = Math.Min((item.Weight ?? 0m) + (weight ?? 0m), product.Stock);
                item.Weight = newWeight;
                item.LineTotal = CalculateLineTotal(item.UnitPrice, newWeight);
                await PersistAsync();
                NotifyStateChanged();
                return;
            }
        }

        var clampedWeight = product.UnitType == "Weight" ? Math.Min(weight ?? 0m, product.Stock) : (decimal?)null;
        var lineQuantity = product.UnitType == "Weight" ? clampedWeight ?? 0m : quantity;

        _items.Add(new CartItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            Barcode = product.Barcode,
            UnitType = product.UnitType,
            UnitPrice = unitPrice,
            TaxRate = product.TaxRate,
            Quantity = product.UnitType == "Weight" ? 1 : quantity,
            Weight = clampedWeight,
            Stock = product.Stock,
            LineTotal = CalculateLineTotal(unitPrice, lineQuantity)
        });

        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task SelectNext()
    {
        if (_items.Count == 0)
        {
            SelectedIndex = -1;
            return;
        }
        SelectedIndex = Math.Min(SelectedIndex + 1, _items.Count - 1);
        NotifyStateChanged();
        await Task.Yield();
    }

    public async Task SelectPrevious()
    {
        if (_items.Count == 0)
        {
            SelectedIndex = -1;
            return;
        }
        SelectedIndex = Math.Max(SelectedIndex - 1, -1);
        NotifyStateChanged();
        await Task.Yield();
    }

    public Task RemoveSelected()
    {
        if (SelectedIndex >= 0 && SelectedIndex < _items.Count)
        {
            return RemoveItem(SelectedIndex);
        }
        SelectedIndex = -1;
        NotifyStateChanged();
        return Task.CompletedTask;
    }

    public async Task RemoveItem(int index)
    {
        if (index >= 0 && index < _items.Count)
        {
            _items.RemoveAt(index);
            if (SelectedIndex >= _items.Count)
                SelectedIndex = _items.Count - 1;
            await PersistAsync();
            NotifyStateChanged();
        }
    }

    public async Task UpdateQuantity(int index, decimal qty)
    {
        if (index < 0 || index >= _items.Count) return;

        if (qty <= 0)
        {
            await RemoveItem(index);
            return;
        }

        var item = _items[index];
        if (item.UnitType == "Weight")
        {
            var maxWeight = Math.Max(item.Weight ?? 0m, item.Stock);
            var newWeight = Math.Min(qty, maxWeight);
            if (newWeight <= 0)
            {
                await RemoveItem(index);
                return;
            }
            item.Weight = newWeight;
            item.LineTotal = CalculateLineTotal(item.UnitPrice, newWeight);
        }
        else
        {
            var maxQuantity = Math.Max(item.Quantity, (int)Math.Floor(item.Stock));
            var newQuantity = Math.Min((int)qty, maxQuantity);
            if (newQuantity <= 0)
            {
                await RemoveItem(index);
                return;
            }
            item.Quantity = newQuantity;
            item.LineTotal = CalculateLineTotal(item.UnitPrice, newQuantity);
        }

        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task ClearCart()
    {
        _items.Clear();
        SelectedIndex = -1;
        await PersistAsync();
        NotifyStateChanged();
    }

    public decimal GetSubTotal() => RoundMoney(_items.Sum(i => i.LineTotal));

    public decimal GetTaxTotal() => RoundMoney(_items.Sum(i => CalculateLineTotal(i.LineTotal, i.TaxRate)));

    public decimal GetTotal() => RoundMoney(GetSubTotal() + GetTaxTotal());

    private static decimal CalculateLineTotal(decimal unitPrice, decimal quantity) => RoundMoney(unitPrice * quantity);

    private static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private async Task PersistAsync()
    {
        await LocalStorage.SetItemAsync(_jsRuntime, StorageKey, JsonSerializer.Serialize(_items));
    }

    private void NotifyStateChanged() => OnChange?.Invoke();
}
