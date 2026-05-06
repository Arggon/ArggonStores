using System.Text.Json;
using Microsoft.JSInterop;
using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class CartState
{
    private readonly IJSRuntime _jsRuntime;
    private const string StorageKey = "pos_cart";
    private List<CartItem> _items = new();

    public IReadOnlyList<CartItem> Items => _items;
    public event Action? OnChange;

    public CartState(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    public async Task InitializeAsync()
    {
        try
        {
            var stored = await _jsRuntime.InvokeAsync<string?>("localStorageHelper.getItem", StorageKey);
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

    public void AddItem(ProductDto product, decimal? weight = null, int quantity = 1)
    {
        var unitPrice = product.UnitPrice ?? product.Price ?? 0;
        var measuredQuantity = product.UnitType == "Weight" ? weight ?? 0 : quantity;

        if (product.UnitType == "Unit")
        {
            var existingIndex = _items.FindIndex(i => i.ProductId == product.Id && i.UnitType == "Unit");
            if (existingIndex >= 0)
            {
                var item = _items[existingIndex];
                var newQuantity = item.Quantity + quantity;
                _items[existingIndex] = item with { Quantity = newQuantity, LineTotal = CalculateLineTotal(item.UnitPrice, newQuantity) };
                PersistAsync();
                NotifyStateChanged();
                return;
            }
        }

        _items.Add(new CartItem
        {
            ProductId = product.Id.ToString(),
            ProductName = product.Name,
            Barcode = product.Barcode,
            UnitType = product.UnitType,
            UnitPrice = unitPrice,
            TaxRate = product.TaxRate,
            Quantity = product.UnitType == "Weight" ? 1 : quantity,
            Weight = product.UnitType == "Weight" ? weight : null,
            LineTotal = CalculateLineTotal(unitPrice, measuredQuantity)
        });

        PersistAsync();
        NotifyStateChanged();
    }

    public void RemoveItem(int index)
    {
        if (index >= 0 && index < _items.Count)
        {
            _items.RemoveAt(index);
            PersistAsync();
            NotifyStateChanged();
        }
    }

    public void UpdateQuantity(int index, decimal qty)
    {
        if (index < 0 || index >= _items.Count) return;

        if (qty <= 0)
        {
            RemoveItem(index);
            return;
        }

        var item = _items[index];
        if (item.UnitType == "Weight")
        {
            _items[index] = item with { Weight = qty, LineTotal = CalculateLineTotal(item.UnitPrice, qty) };
        }
        else
        {
            _items[index] = item with { Quantity = (int)qty, LineTotal = CalculateLineTotal(item.UnitPrice, (int)qty) };
        }

        PersistAsync();
        NotifyStateChanged();
    }

    public void ClearCart()
    {
        _items.Clear();
        PersistAsync();
        NotifyStateChanged();
    }

    public decimal GetSubTotal() => RoundMoney(_items.Sum(i => i.LineTotal));

    public decimal GetTaxTotal() => RoundMoney(_items.Sum(i => CalculateLineTotal(i.LineTotal, i.TaxRate)));

    public decimal GetTotal() => RoundMoney(GetSubTotal() + GetTaxTotal());

    private static decimal CalculateLineTotal(decimal unitPrice, decimal quantity) => RoundMoney(unitPrice * quantity);

    private static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private void PersistAsync()
    {
        _ = _jsRuntime.InvokeVoidAsync("localStorageHelper.setItem", StorageKey, JsonSerializer.Serialize(_items));
    }

    private void NotifyStateChanged() => OnChange?.Invoke();
}
