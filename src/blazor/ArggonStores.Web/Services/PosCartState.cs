using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public class PosCartState : CartStateBase<CartItem>, ICartState
{
    private const string StorageKey = "pos_cart";

    private readonly ILogger<PosCartState> _logger;
    private readonly IFeatureFlags _featureFlags;

    public int SelectedIndex { get; set; } = -1;

    public PosCartState(LocalStorage storage, ILogger<PosCartState> logger, IFeatureFlags featureFlags, TimeProvider? timeProvider = null) : base(storage, logger, timeProvider)
    {
        _logger = logger;
        _featureFlags = featureFlags;
    }

    public override async Task InitializeAsync()
    {


        await FlushPendingPersistAndSwallowAsync();

        await RunGatedAsync(async () =>
        {
            try
            {
                var stored = await Storage.GetItemAsStringAsync(StorageKey);
                if (!string.IsNullOrEmpty(stored))
                {
                    var items = JsonSerializer.Deserialize<List<CartItem>>(stored, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (items != null)
                    {
                        MutableItems.Clear();




















                        foreach (var item in items)
                        {


                            if (item.UnitPrice < 0)
                                continue;












                            if (item.UnitType == CartItem.UnitTypeWeight)
                            {




                                if (item.Weight is not > 0)
                                    continue;





















                                var clampedWeight = Math.Min(item.Weight.Value, CartLimits.MaxQuantityPerLine);
                                var snappedWeight = CartItem.SnapToGrid(clampedWeight, item.UnitType);
                                if (snappedWeight <= 0)
                                    continue;
                                item.Weight = snappedWeight;
                            }
                            else
                            {





                                var clampedQuantity = Math.Min(item.Quantity, CartLimits.MaxQuantityPerLine);
                                var snappedQuantity = CartItem.SnapToGrid(clampedQuantity, item.UnitType);
                                if (snappedQuantity <= 0)
                                    continue;
                                item.Quantity = snappedQuantity;
                            }

                            MutableItems.Add(item);
                        }
                        NotifyStateChanged();
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load persisted POS cart");
            }
        });
    }

    public async Task<CartAddOutcome> AddItem(ProductDto product, decimal? weight = null, int quantity = 1)
    {













        var outcome = CartAddOutcome.Added;

        await RunGatedAsync(async () =>
        {
            if (!HasAvailableStock(product))
            {
                outcome = CartAddOutcome.OutOfStock;








                RefreshStockSnapshotOnRefusal(product);
                return;
            }

            var unitPrice = product.Price;

            if (product.UnitType == CartItem.UnitTypeUnit)
            {
                var existingIndex = MutableItems.FindIndex(i => i.ProductId == product.Id && i.UnitType == CartItem.UnitTypeUnit);
                if (existingIndex >= 0)
                {
                    var item = MutableItems[existingIndex];
                    item.Stock = product.Stock;



                    var maxQuantity = (int)GetStockCap(item);
                    var newQuantity = Math.Min(SaturatingMath.Add(item.Quantity, quantity), maxQuantity);
                    item.Quantity = newQuantity;
                    item.LineTotal = CalculateLineTotal(item.UnitPrice, newQuantity);
                    SchedulePersist();
                    NotifyStateChanged();
                    return;
                }
            }
            else if (product.UnitType == "Weight")
            {
                var existingIndex = MutableItems.FindIndex(i => i.ProductId == product.Id && i.UnitType == "Weight");
                if (existingIndex >= 0)
                {
                    var item = MutableItems[existingIndex];
                    item.Stock = product.Stock;




                    var newWeight = Math.Min(SaturatingMath.Add(item.Weight ?? 0m, weight ?? 0m), GetStockCap(item));
                    item.Weight = newWeight;
                    item.LineTotal = CalculateLineTotal(item.UnitPrice, newWeight);
                    SchedulePersist();
                    NotifyStateChanged();
                    return;
                }
            }

            var clampedWeight = product.UnitType == "Weight" ? Math.Min(weight ?? 0m, product.Stock) : (decimal?)null;
            var lineQuantity = product.UnitType == "Weight" ? clampedWeight ?? 0m : quantity;

            MutableItems.Add(new CartItem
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

            SchedulePersist();
            NotifyStateChanged();
        });

        return outcome;
    }

    public async Task SelectNext()
    {
        if (MutableItems.Count == 0)
        {
            SelectedIndex = -1;
            return;
        }
        SelectedIndex = Math.Min(SelectedIndex + 1, MutableItems.Count - 1);
        NotifyStateChanged();
        await Task.Yield();
    }

    public async Task SelectPrevious()
    {
        if (MutableItems.Count == 0)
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
        if (SelectedIndex >= 0 && SelectedIndex < MutableItems.Count)
        {
            return RemoveItem(SelectedIndex);
        }
        SelectedIndex = -1;
        NotifyStateChanged();
        return Task.CompletedTask;
    }

    public async Task RemoveItem(int index)
        => await RunGatedAsync(() => RemoveItemCoreAsync(index));


    private async Task RemoveItemCoreAsync(int index)
    {
        if (index >= 0 && index < MutableItems.Count)
        {
            MutableItems.RemoveAt(index);
            if (SelectedIndex >= MutableItems.Count)
                SelectedIndex = MutableItems.Count - 1;
            SchedulePersist();
            NotifyStateChanged();
        }
    }

    public async Task UpdateQuantity(int index, decimal qty)
        => await RunGatedAsync(() => UpdateQuantityCoreAsync(index, qty));



    private async Task UpdateQuantityCoreAsync(int index, decimal qty)
    {
        if (index < 0 || index >= MutableItems.Count) return;

        if (qty <= 0)
        {
            await RemoveItemCoreAsync(index);
            return;
        }

        var item = MutableItems[index];
        if (item.UnitType == "Weight")
        {
            var maxWeight = GetStockCap(item);









            var newWeight = Math.Min(CartItem.SnapToGrid(qty, item.UnitType), maxWeight);
            if (newWeight <= 0)
            {
                await RemoveItemCoreAsync(index);
                return;
            }
            item.Weight = newWeight;
            item.LineTotal = CalculateLineTotal(item.UnitPrice, newWeight);
        }
        else
        {
            var maxQuantity = (int)GetStockCap(item);


            var newQuantity = Math.Min((int)Math.Clamp(qty, 0m, int.MaxValue), maxQuantity);
            if (newQuantity <= 0)
            {
                await RemoveItemCoreAsync(index);
                return;
            }
            item.Quantity = newQuantity;
            item.LineTotal = CalculateLineTotal(item.UnitPrice, newQuantity);
        }

        SchedulePersist();
        NotifyStateChanged();
    }

    public async Task ClearCart()
    {
        await RunGatedAsync(async () =>
        {
            MutableItems.Clear();
            SelectedIndex = -1;
            SchedulePersist();
            NotifyStateChanged();
        });
    }





    public decimal GetSubTotal() => RoundMoney(SaturatingMath.Sum(MutableItems.Select(i => i.LineTotal)));



    public bool AreTaxesEnabled => _featureFlags.AreTaxesEnabled;



    public decimal GetTaxTotal() =>
        AreTaxesEnabled
            ? RoundMoney(SaturatingMath.Sum(MutableItems.Select(i => CalculateLineTotal(i.LineTotal, i.TaxRate))))
            : 0m;

    public decimal GetTotal() => RoundMoney(SaturatingMath.Add(GetSubTotal(), GetTaxTotal()));











    public bool HasAvailableStock(ProductDto product)
        => product.UnitType == CartItem.UnitTypeWeight
            ? Math.Max(0m, product.Stock - CartQuantityMath.ReservedWeightFor(MutableItems, product.Id, CartItem.UnitTypeWeight)) > 0
            : Math.Max(0m, Math.Floor(product.Stock) - Math.Floor(CartQuantityMath.ReservedQuantityFor(MutableItems, product.Id, CartItem.UnitTypeUnit))) >= 1;












    private void RefreshStockSnapshotOnRefusal(ProductDto product) => RefreshStockSnapshotCore(product);











    public Task RefreshStockSnapshot(ProductDto product)
        => RunGatedAsync(() =>
        {
            RefreshStockSnapshotCore(product);
            return Task.CompletedTask;
        });



    private void RefreshStockSnapshotCore(ProductDto product)
    {
        var index = MutableItems.FindIndex(i => i.ProductId == product.Id && i.UnitType == product.UnitType);
        if (index < 0)
        {
            return;
        }

        var item = MutableItems[index];
        if (item.Stock == product.Stock)
        {
            return;
        }

        item.Stock = product.Stock;
        SchedulePersist();
        NotifyStateChanged();
    }















    public decimal GetStockCap(CartItem item) =>
        item.UnitType == "Weight"
            ? Math.Max(0m, Math.Max(item.Weight ?? 0m, item.Stock))
            : Math.Min(
                Math.Max(item.Quantity, (int)Math.Floor(Math.Clamp(item.Stock, 0m, int.MaxValue))),
                int.MaxValue);



    private static decimal CalculateLineTotal(decimal unitPrice, decimal quantity)
        => RoundMoney(SaturatingMath.Multiply(unitPrice, quantity));

    protected override async Task PersistAsync()
    {
        await Storage.SetItemAsync(StorageKey, JsonSerializer.Serialize(Items));
    }
}
