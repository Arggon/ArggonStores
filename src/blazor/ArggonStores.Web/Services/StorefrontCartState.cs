using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public class StorefrontCartState : CartStateBase<CartItem>, IStorefrontCartState
{
    private readonly IStorefrontService _storefrontService;
    private readonly ILogger<StorefrontCartState> _logger;
    private readonly IFeatureFlags _featureFlags;
    private readonly TimeProvider _timeProvider;
    private string _subdomain = string.Empty;
    private Guid? _currentCartId;
    private const string StorageKeyPrefix = "storefront_cart_";
    private const string CartSyncFailedMessage = "No pudimos guardar tu carrito. Intentalo de nuevo.";
    private const string CartRateLimitedCode = "cart-rate-limited";






    private string? _initializedForSubdomain;









    private enum CartMutationKind { Add, Update, Remove, Clear }










    private readonly record struct PendingMutation(
        CartMutationKind Kind,
        Guid? ProductId,
        decimal AddDelta);

    private PendingMutation? _pendingMutation;







    private bool _deletePending;



    private readonly Dictionary<Guid, CartLineError> _lineErrors = new();

    public IReadOnlyDictionary<Guid, CartLineError> LineErrors => _lineErrors;








    private DateTimeOffset? _rateLimitedUntil;

    internal DateTimeOffset? RateLimitedUntil => _rateLimitedUntil;






    private StorefrontRemovedLineSnapshot? _pendingUndo;

    public StorefrontRemovedLineSnapshot? PendingUndo => _pendingUndo;


    public event Action? OnPendingUndoChanged;



    private void NotifyPendingUndoChanged()
    {
        try
        {
            OnPendingUndoChanged?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Storefront cart OnPendingUndoChanged subscriber threw");
        }
    }




    private CartLineError? _cartError;

    public CartLineError? CartError => _cartError;






    private bool _isSyncing;

    public bool IsSyncing => _isSyncing;




















    private bool _syncPending;

    internal bool SyncPendingForTests => _syncPending;

    private void SetSyncing(bool value)
    {
        if (_isSyncing == value)
            return;

        _isSyncing = value;
        NotifyStateChanged();
    }


    public Guid? CurrentCartId => _currentCartId;

    public StorefrontCartState(LocalStorage storage, IStorefrontService storefrontService, ILogger<StorefrontCartState> logger, IFeatureFlags featureFlags, TimeProvider? timeProvider = null)
        : base(storage, logger, timeProvider)
    {
        _storefrontService = storefrontService;
        _logger = logger;
        _featureFlags = featureFlags;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public void SetSubdomain(string subdomain) => _subdomain = subdomain;






    private string? _customerAccessToken;









    public void SetCustomerToken(string? accessToken)
    {
        var hadToken = !string.IsNullOrEmpty(_customerAccessToken);
        var hasToken = !string.IsNullOrEmpty(accessToken);
        _customerAccessToken = accessToken;
        if (hadToken != hasToken)
            _syncPending = true;
    }

    private string StorageKey => $"{StorageKeyPrefix}{_subdomain}";







    public override async Task InitializeAsync()
    {




        await FlushPendingPersistAndSwallowAsync();

        await RunGatedAsync(async () =>
        {
            if (_initializedForSubdomain == _subdomain)
                return;

            var replacedItems = MutableItems.Count > 0;
            MutableItems.Clear();





            if (!string.IsNullOrEmpty(_initializedForSubdomain) && _initializedForSubdomain != _subdomain)
            {
                _currentCartId = null;
                _deletePending = false;


                _lineErrors.Clear();
                _cartError = null;
            }

            var notified = false;
            try
            {
                var stored = await Storage.GetItemAsStringAsync(StorageKey);
                if (!string.IsNullOrEmpty(stored))
                {
                    var data = JsonSerializer.Deserialize<StorefrontCartData>(stored);
                    if (data != null)
                    {
                        foreach (var item in data.Items)
                        {
                            if (!Guid.TryParse(item.ProductId, out var productGuid))
                                continue;




                            if (item.Quantity <= 0 || (item.UnitPrice ?? 0) < 0)
                                continue;




















                            var clampedQuantity = Math.Min(item.Quantity, CartLimits.MaxQuantityPerLine);

                            MutableItems.Add(new CartItem
                            {
                                ProductId = productGuid,
                                ProductName = item.ProductName ?? string.Empty,
                                Barcode = item.Barcode,
                                UnitType = item.UnitType ?? CartItem.UnitTypeUnit,
                                UnitPrice = item.UnitPrice ?? 0,
                                TaxRate = item.TaxRate ?? 0,
                                Quantity = clampedQuantity,






                                Stock = Math.Clamp(item.Stock ?? 0, 0m, int.MaxValue)
                            });
                        }
                        NotifyStateChanged();
                        notified = true;
                    }
                }




                if (!string.IsNullOrEmpty(_subdomain))
                {
                    _initializedForSubdomain = _subdomain;






                    _syncPending = MutableItems.Count > 0;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load persisted cart for storefront {Subdomain}", _subdomain);
            }



            if (replacedItems && !notified)
                NotifyStateChanged();
        });
    }

    public Task<CartAddOutcome> AddItem(StorefrontProductDto product)
        => AddItem(product, CartItem.QuantityGridFor(product.UnitType));

    public async Task<CartAddOutcome> AddItem(StorefrontProductDto product, decimal quantity)
    {



















        var outcome = CartAddOutcome.Added;

        await RunGatedAsync(async () =>
        {
            if (!product.InStock || quantity <= 0 || quantity > SellableStockFor(product))
            {
                outcome = CartAddOutcome.OutOfStock;







                RefreshStockSnapshotOnRefusal(product);
                return;
            }

            var existingIndex = MutableItems.FindIndex(i => i.ProductId == product.Id);




            if (existingIndex >= 0)
            {
                var existing = MutableItems[existingIndex];


                existing.Quantity = SaturatingMath.Add(existing.Quantity, quantity);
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
                    Quantity = quantity,
                    Stock = product.AvailableStock
                });
            }

            SchedulePersist();
            _pendingMutation = new PendingMutation(CartMutationKind.Add, product.Id, quantity);

            _syncPending = true;

            ClearPendingUndoCore();
            await SyncCartWithServerCoreWithIntentResetAsync();
            NotifyStateChanged();
        });

        return outcome;
    }






    private decimal SellableStockFor(StorefrontProductDto product)
        => Math.Max(0m, product.AvailableStock
            - CartQuantityMath.SumQuantityFor(MutableItems, product.Id, product.UnitType));











    private void RefreshStockSnapshotOnRefusal(StorefrontProductDto product) => RefreshStockSnapshotCore(product);

















    public Task RefreshStockSnapshot(StorefrontProductDto product)
        => RunGatedAsync(() =>
        {
            RefreshStockSnapshotCore(product);
            return Task.CompletedTask;
        });



    private void RefreshStockSnapshotCore(StorefrontProductDto product)
    {
        var index = MutableItems.FindIndex(i => i.ProductId == product.Id);
        if (index < 0)
        {
            return;
        }

        var item = MutableItems[index];
        if (item.Stock == product.AvailableStock)
        {
            return;
        }

        item.Stock = product.AvailableStock;
        SchedulePersist();
        NotifyStateChanged();
    }

    public async Task RemoveItem(Guid productId)
        => await RunGatedAsync(() => RemoveItemCoreAsync(productId));






    private async Task SyncCartWithServerCoreWithIntentResetAsync()
    {
        try
        {
            await SyncCartWithServerCoreAsync();
        }
        finally
        {
            _pendingMutation = null;
        }
    }


    private async Task RemoveItemCoreAsync(Guid productId)
    {
        var existingIndex = MutableItems.FindIndex(i => i.ProductId == productId);
        if (existingIndex >= 0)
        {


            var removed = MutableItems[existingIndex];
            _pendingUndo = new StorefrontRemovedLineSnapshot(
                removed.ProductId,
                removed.ProductName,
                removed.Quantity,
                removed.UnitType,
                removed.UnitPrice,
                removed.TaxRate);
            MutableItems.RemoveAt(existingIndex);

            _lineErrors.Remove(productId);
            SchedulePersist();



            NotifyStateChanged();
            NotifyPendingUndoChanged();
            _pendingMutation = new PendingMutation(CartMutationKind.Remove, ProductId: null, AddDelta: 0);

            _syncPending = true;
            await SyncCartWithServerCoreWithIntentResetAsync();
            NotifyStateChanged();
        }
    }


    private void ClearPendingUndoCore()
    {
        if (_pendingUndo is null)
            return;

        _pendingUndo = null;
        NotifyPendingUndoChanged();
    }

    public void DismissPendingUndo()



        => ClearPendingUndoCore();








    public void DismissPendingUndo(StorefrontRemovedLineSnapshot expected)
    {
        if (_pendingUndo is null || !ReferenceEquals(_pendingUndo, expected))
            return;

        ClearPendingUndoCore();
    }

    public async Task UndoRemoveAsync()
        => await RunGatedAsync(UndoRemoveCoreAsync);




    private async Task UndoRemoveCoreAsync()
    {
        if (_pendingUndo is not { } snapshot)
            return;




        var existingIndex = MutableItems.FindIndex(i => i.ProductId == snapshot.ProductId);
        if (existingIndex >= 0)
        {



            MutableItems[existingIndex].Quantity = SaturatingMath.Add(MutableItems[existingIndex].Quantity, snapshot.Quantity);
        }
        else
        {
            MutableItems.Add(new CartItem
            {
                ProductId = snapshot.ProductId,
                ProductName = snapshot.ProductName,
                UnitType = snapshot.UnitType,
                UnitPrice = snapshot.UnitPrice,
                TaxRate = snapshot.TaxRate,
                Quantity = snapshot.Quantity
            });
        }

        SchedulePersist();


        ClearPendingUndoCore();
        NotifyStateChanged();





        StorefrontProductDto? product = null;
        try
        {
            var result = await _storefrontService.GetStorefrontProductAsync(snapshot.ProductId, _subdomain, CancellationToken.None);
            product = result.Data;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not refresh product {ProductId} for undo restore; using snapshot values.", snapshot.ProductId);
        }

        if (product is { } fresh)
        {
            existingIndex = MutableItems.FindIndex(i => i.ProductId == snapshot.ProductId);
            if (existingIndex >= 0)
            {
                var line = MutableItems[existingIndex];



                if (line.ProductName != fresh.Name || line.Barcode != fresh.Barcode
                    || line.UnitPrice != fresh.Price || line.TaxRate != fresh.TaxRate
                    || line.Stock != fresh.AvailableStock)
                {
                    line.ProductName = fresh.Name;
                    line.Barcode = fresh.Barcode;
                    line.UnitPrice = fresh.Price;
                    line.TaxRate = fresh.TaxRate;
                    line.Stock = fresh.AvailableStock;
                    SchedulePersist();
                    NotifyStateChanged();
                }
            }
        }



        _pendingMutation = new PendingMutation(CartMutationKind.Add, snapshot.ProductId, snapshot.Quantity);

        _syncPending = true;
        await SyncCartWithServerCoreWithIntentResetAsync();
        NotifyStateChanged();
    }




    public async Task UpdateQuantity(Guid productId, decimal quantity)
        => await RunGatedAsync(() => UpdateQuantityCoreAsync(productId, quantity));

    public async Task ApplyServerQuantity(Guid productId)
        => await RunGatedAsync(() => ApplyServerQuantityCoreAsync(productId));



    private async Task UpdateQuantityCoreAsync(Guid productId, decimal quantity)
    {
        if (quantity <= 0)
        {
            await RemoveItemCoreAsync(productId);
            return;
        }

        var existingIndex = MutableItems.FindIndex(i => i.ProductId == productId);
        if (existingIndex >= 0)
        {
            var item = MutableItems[existingIndex];
            item.Quantity = quantity;

            _lineErrors.Remove(productId);
            SchedulePersist();
            _pendingMutation = new PendingMutation(CartMutationKind.Update, productId, AddDelta: 0);

            _syncPending = true;

            ClearPendingUndoCore();
            await SyncCartWithServerCoreWithIntentResetAsync();
            NotifyStateChanged();
        }
    }




    private async Task ApplyServerQuantityCoreAsync(Guid productId)
    {
        if (!_lineErrors.TryGetValue(productId, out var error))
            return;

        var existingIndex = MutableItems.FindIndex(i => i.ProductId == productId);
        if (existingIndex < 0)
        {

            _lineErrors.Remove(productId);
            return;
        }

        var targetQuantity = error.ServerQuantity ?? MutableItems[existingIndex].Stock;
        if (targetQuantity is not > 0)
            return;

        MutableItems[existingIndex].Quantity = targetQuantity;
        _lineErrors.Remove(productId);
        SchedulePersist();
        _pendingMutation = new PendingMutation(CartMutationKind.Update, productId, AddDelta: 0);

        _syncPending = true;

        ClearPendingUndoCore();
        await SyncCartWithServerCoreWithIntentResetAsync();
        NotifyStateChanged();
    }

    public async Task ClearCart()
    {
        await RunGatedAsync(async () =>
        {
            MutableItems.Clear();
            _lineErrors.Clear();
            SchedulePersist();
            _pendingMutation = new PendingMutation(CartMutationKind.Clear, ProductId: null, AddDelta: 0);


            _syncPending = true;


            ClearPendingUndoCore();
            await SyncCartWithServerCoreWithIntentResetAsync();
            NotifyStateChanged();
        });
    }





    public async Task ClearCartAfterOrder()
    {
        await RunGatedAsync(() =>
        {
            MutableItems.Clear();
            _lineErrors.Clear();
            _cartError = null;
            SchedulePersist();
            _currentCartId = null;
            _deletePending = false;
            _pendingMutation = null;



            _syncPending = false;


            ClearPendingUndoCore();
            NotifyStateChanged();
            return Task.CompletedTask;
        });
    }







    private static decimal LineAmount(CartItem i) => SaturatingMath.Multiply(i.UnitPrice, i.Quantity);

    public decimal GetSubTotal() =>
        RoundMoney(SaturatingMath.Sum(MutableItems.Select(LineAmount)));



    public bool AreTaxesEnabled => _featureFlags.AreTaxesEnabled;

    public decimal GetTaxTotal() =>
        AreTaxesEnabled
            ? RoundMoney(SaturatingMath.Sum(MutableItems.Select(i => SaturatingMath.Multiply(LineAmount(i), i.TaxRate))))
            : 0m;






    public decimal GetEffectiveLineAmount(CartItem item) =>
        RoundMoney(AreTaxesEnabled
            ? SaturatingMath.Add(LineAmount(item), SaturatingMath.Multiply(LineAmount(item), item.TaxRate))
            : LineAmount(item));

    public decimal GetTotal() => RoundMoney(SaturatingMath.Add(GetSubTotal(), GetTaxTotal()));

    public async Task SyncCartWithServer()
        => await RunGatedAsync(SyncCartWithServerCoreAsync);

















    private async Task SyncCartWithServerCoreAsync()
    {
        if (!_syncPending)
        {
            _logger.LogDebug("Cart sync skipped: no unsynced changes since the last aligned outcome");
            return;
        }

        SetSyncing(true);
        try
        {
            await SyncCartWithServerCoreInternalAsync();
        }
        finally
        {
            SetSyncing(false);
        }
    }

















    private void SnapOffGridQuantitiesForSync()
    {
        var changed = false;
        for (var i = MutableItems.Count - 1; i >= 0; i--)
        {
            var line = MutableItems[i];
            var snapped = CartItem.SnapToGrid(line.Quantity, line.UnitType);
            if (snapped <= 0)
            {
                MutableItems.RemoveAt(i);

                _lineErrors.Remove(line.ProductId);
                changed = true;
            }
            else if (snapped != line.Quantity)
            {
                line.Quantity = snapped;
                changed = true;
            }
        }




        if (_pendingMutation is { } pending)
        {
            switch (pending.Kind)
            {
                case CartMutationKind.Add when pending.ProductId is { } addProductId && pending.AddDelta > 0:
                    {
                        var addUnitType = MutableItems.FirstOrDefault(i => i.ProductId == addProductId)?.UnitType;
                        var snappedDelta = CartItem.SnapToGrid(pending.AddDelta, addUnitType);
                        if (snappedDelta > 0 && snappedDelta != pending.AddDelta)
                            _pendingMutation = pending with { AddDelta = snappedDelta };
                        break;
                    }

                case CartMutationKind.Add:
                case CartMutationKind.Update:
                case CartMutationKind.Remove:
                case CartMutationKind.Clear:
                    break;
            }
        }

        if (changed)
            SchedulePersist();
    }




    private async Task SyncCartWithServerCoreInternalAsync()
    {


        SnapOffGridQuantitiesForSync();

        SchedulePersist();






        if (_rateLimitedUntil is { } rateLimitedUntil)
        {
            var now = _timeProvider.GetUtcNow();
            if (now < rateLimitedUntil)
            {
                _logger.LogDebug(
                    "Cart sync suppressed by CartPolicy rate limit for {Seconds}s more",
                    Math.Ceiling((rateLimitedUntil - now).TotalSeconds));
                return;
            }

            _rateLimitedUntil = null;
        }

        if (MutableItems.Count == 0)
        {
            if (!_currentCartId.HasValue)
            {




                _syncPending = false;
                return;
            }




            var isRetry = _deletePending;
            try
            {
                if (isRetry)
                    _logger.LogInformation("Retrying pending server-cart delete for cart {CartId}", _currentCartId);

                await _storefrontService.DeleteCartAsync(_currentCartId.Value, _subdomain);
                _currentCartId = null;
                _deletePending = false;

                _cartError = null;

                _syncPending = false;
            }
            catch (ApiException ex) when (ex.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
            {



                _logger.LogWarning(ex, "Server cart {CartId} already deleted (404); releasing identity.", _currentCartId);
                _currentCartId = null;
                _deletePending = false;


                _syncPending = false;
            }
            catch (ApiException ex) when (TryGetCartRateLimitDelay(ex, _timeProvider.GetUtcNow(), out var deleteDelay))
            {



                ApplyRateLimitBackoff(deleteDelay);
            }
            catch (Exception ex)
            {


                _deletePending = true;
                _logger.LogWarning(ex, "Error clearing cart on the server; delete retry pending for cart {CartId}", _currentCartId);



                _cartError = new CartLineError(
                    Code: "cart-sync-failed",
                    DisplayMessage: BuildGenericSyncFailedMessage(CartSyncFailedMessage, ex),
                    ServerQuantity: null);
            }

            return;
        }

        try
        {
            await UpsertLocalItemsAsync();
        }
        catch (ApiException ex) when (_currentCartId.HasValue && ex.StatusCode == (int)System.Net.HttpStatusCode.Conflict)
        {



            await ResolveConflictWithServerAsync();
        }
        catch (ApiException ex) when (_currentCartId.HasValue && ex.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
        {
            _logger.LogWarning(ex, "Server cart {CartId} not found, clearing and retrying.", _currentCartId);
            _currentCartId = null;
            _deletePending = false;
            await SyncCartWithServerCoreInternalAsync();
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error syncing cart with the server");
            RecordLineErrorFromSyncFailure(ex);
        }
    }










    private void RecordLineErrorFromSyncFailure(Exception ex)
    {




        if (ex is ApiException rateLimitException
            && TryGetCartRateLimitDelay(rateLimitException, _timeProvider.GetUtcNow(), out var rateLimitDelay))
        {
            ApplyRateLimitBackoff(rateLimitDelay);
            return;
        }



        Guid? pendingProductId = _pendingMutation is { } pending
            ? pending.Kind switch
            {
                CartMutationKind.Add or CartMutationKind.Update => pending.ProductId,
                CartMutationKind.Remove or CartMutationKind.Clear => null,
            }
            : null;





        string? code = null;
        decimal? serverAvailableQuantity = null;
        decimal? serverRequestedQuantity = null;
        Guid? rejectedProductId = null;
        string? serverDetail = null;
        if (ex is ApiException apiException && apiException.TryGetProblemDetails(out var problemDetails)
            && problemDetails?.Extensions is { } extensions)
        {
            if (extensions.TryGetValue(CartErrorCodes.CodeKey, out var codeElement)
                && codeElement.ValueKind == JsonValueKind.String)
            {
                code = codeElement.GetString();
            }

            if (extensions.TryGetValue(CartSyncErrorMetadata.AvailableQuantity, out var quantityElement)
                && quantityElement.ValueKind == JsonValueKind.Number
                && quantityElement.TryGetDecimal(out var quantity))
            {
                serverAvailableQuantity = quantity;
            }





            if (extensions.TryGetValue(CartSyncErrorMetadata.ProductId, out var rejectedProductElement)
                && rejectedProductElement.ValueKind == JsonValueKind.String
                && Guid.TryParse(rejectedProductElement.GetString(), out var parsedRejectedProduct))
            {
                rejectedProductId = parsedRejectedProduct;
            }



            if (extensions.TryGetValue(CartSyncErrorMetadata.RequestedQuantity, out var requestedQuantityElement)
                && requestedQuantityElement.ValueKind == JsonValueKind.Number
                && requestedQuantityElement.TryGetDecimal(out var requestedQuantity))
            {
                serverRequestedQuantity = requestedQuantity;
            }






            serverDetail = SanitizeServerDetail(problemDetails.Detail);
        }







        var line = (rejectedProductId is { } rejected
                ? MutableItems.FirstOrDefault(i => i.ProductId == rejected)
                : null)
            ?? MutableItems.FirstOrDefault(i => i.ProductId == pendingProductId);
        if (line is null)
        {
            _cartError = new CartLineError(
                Code: "cart-sync-failed",
                DisplayMessage: CartSyncFailedMessage,
                ServerQuantity: null);
            return;
        }

        var insufficientStock = code == CartErrorCodes.InsufficientStock;





        if (code == CartErrorCodes.TooManyLines)
        {
            _lineErrors[line.ProductId] = new CartLineError(
                Code: CartErrorCodes.TooManyLines,
                DisplayMessage: "El carrito tiene demasiados productos. Eliminá algunas líneas e intentalo de nuevo.",
                ServerQuantity: null);
            return;
        }





        if (code == CartErrorCodes.QuantityTooLarge)
        {
            _lineErrors[line.ProductId] = new CartLineError(
                Code: CartErrorCodes.QuantityTooLarge,
                DisplayMessage: "La cantidad solicitada supera el máximo permitido por producto. Reducí la cantidad e intentalo de nuevo.",
                ServerQuantity: null);
            return;
        }








        var available = insufficientStock ? serverAvailableQuantity : null;
        _lineErrors[line.ProductId] = new CartLineError(
            Code: insufficientStock ? CartErrorCodes.InsufficientStock : "cart-sync-failed",
            DisplayMessage: insufficientStock
                ? available is > 0
                    ? BuildInsufficientStockMessage(available.Value, serverRequestedQuantity)
                    : "No hay suficiente stock disponible para este producto."
                : BuildGenericSyncFailedMessage("No se pudo guardar el carrito. Volvé a intentarlo.", ex, serverDetail),
            ServerQuantity: available is > 0 ? available : null);
    }





    private static string BuildInsufficientStockMessage(decimal available, decimal? requestedQuantity)
        => requestedQuantity is > 0
            ? $"No hay suficiente stock disponible: pediste {Formatting.FormatQuantityValue(requestedQuantity.Value)} y solo quedan {Formatting.FormatQuantityValue(available)} unidades."
            : $"No hay suficiente stock disponible: solo quedan {Formatting.FormatQuantityValue(available)} unidades.";







    private static string BuildGenericSyncFailedMessage(
        string fallbackMessage,
        Exception ex,
        string? serverDetail = null)
    {
        var detail = serverDetail ?? SanitizeServerDetail(
            ex is ApiException apiException
            && apiException.TryGetProblemDetails(out var problemDetails)
                ? problemDetails?.Detail
                : null);

        return string.IsNullOrEmpty(detail)
            ? fallbackMessage
            : $"No se pudo guardar el carrito: {detail}";
    }

    private static string? SanitizeServerDetail(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
            return null;

        var collapsed = string.Join(' ', detail.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (collapsed.Length is 0)
            return null;

        return collapsed.Length <= MaxServerDetailLength
            ? collapsed
            : collapsed[..MaxServerDetailLength].TrimEnd() + "…";
    }

    private const int MaxServerDetailLength = 300;





    private static bool TryGetCartRateLimitDelay(ApiException ex, DateTimeOffset now, out TimeSpan delay)
    {
        delay = TimeSpan.Zero;
        if (ex.StatusCode != (int)System.Net.HttpStatusCode.TooManyRequests)
            return false;

        var raw = ex.RetryAfter;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        if (int.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
        {
            if (seconds <= 0)
                return false;

            delay = TimeSpan.FromSeconds(seconds);
            return true;
        }

        if (DateTimeOffset.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var retryAt))
        {
            delay = retryAt - now;
            return delay > TimeSpan.Zero;
        }

        return false;
    }




    private void ApplyRateLimitBackoff(TimeSpan delay)
    {
        _rateLimitedUntil = _timeProvider.GetUtcNow() + delay;
        var seconds = (int)Math.Ceiling(delay.TotalSeconds);
        _logger.LogWarning(
            "Cart sync rate-limited (429); suppressing sync retries for {Seconds}s per Retry-After",
            seconds);
        _cartError = new CartLineError(
            Code: CartRateLimitedCode,
            DisplayMessage: $"Demasiadas solicitudes. Volvé a intentarlo en {seconds} segundos.",
            ServerQuantity: null);
    }

    private async Task<PublicCartDto> UpsertAsync()
        => string.IsNullOrEmpty(_customerAccessToken)
            ? await _storefrontService.CreateOrUpdateCartAsync(BuildUpsertRequest(), _subdomain)
            : await _storefrontService.CreateOrUpdateCartAsCustomerAsync(BuildUpsertRequest(), _customerAccessToken, _subdomain);



    private async Task UpsertLocalItemsAsync()
    {
        var cart = await UpsertAsync();
        _currentCartId = cart.Id;


        _deletePending = false;

        _lineErrors.Clear();

        _cartError = null;


        _syncPending = false;
        SchedulePersist();
    }

    private CreateOrUpdateCartRequest BuildUpsertRequest() => new()
    {
        CartId = _currentCartId,
        Items = MutableItems.Select(i => new CartLineRequest
        {
            ProductId = i.ProductId,
            Quantity = i.Quantity
        }).ToList()
    };
















    private async Task ResolveConflictWithServerAsync()
    {
        var refreshed = await TryReadServerCartAsync();
        if (refreshed is null)
        {


            _logger.LogWarning("Could not refresh server cart after conflict; keeping local cart.");
            return;
        }






        List<CartItem> resolved = _pendingMutation is not { } pending
            ? MutableItems.ToList()
            : pending.Kind switch
            {
                CartMutationKind.Add => MergeServerCartWithLocalItems(
                    MapServerCartItems(refreshed), MutableItems,
                    pending.ProductId, pending.AddDelta),


                CartMutationKind.Update or CartMutationKind.Remove or CartMutationKind.Clear
                    => MutableItems.ToList(),
            };

        ReplaceItems(resolved);
        SchedulePersist();

        try
        {
            await UpsertLocalItemsAsync();
        }
        catch (ApiException ex) when (ex.StatusCode == (int)System.Net.HttpStatusCode.Conflict)
        {




            var adopted = await TryReadServerCartAsync() ?? refreshed;
            ReplaceItems(MapServerCartItems(adopted));
            _currentCartId = adopted.Id;


            _syncPending = false;
            SchedulePersist();
        }
        catch (ApiException ex) when (ex.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
        {



            _currentCartId = null;
            _deletePending = false;
            await SyncCartWithServerCoreInternalAsync();
        }
        catch (ApiException ex) when (TryGetCartRateLimitDelay(ex, _timeProvider.GetUtcNow(), out var retryDelay))
        {








            ApplyRateLimitBackoff(retryDelay);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error re-syncing cart after conflict");
        }
    }





    private async Task<PublicCartDto?> TryReadServerCartAsync()
    {
        if (!_currentCartId.HasValue)
            return null;

        try
        {
            var result = await _storefrontService.GetCartAsync(_currentCartId.Value, _subdomain);
            return result.Data;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error refreshing server cart {CartId}", _currentCartId);
            return null;
        }
    }





    private List<CartItem> MapServerCartItems(PublicCartDto cart)
    {
        var items = new List<CartItem>(cart.Items.Count);
        foreach (var i in cart.Items)
        {
            items.Add(new CartItem
            {
                ProductId = i.ProductId,
                ProductName = i.ProductName,
                Barcode = i.Barcode,
                UnitPrice = i.UnitPrice,
                TaxRate = i.TaxRate,
                UnitType = i.UnitType,
                Quantity = i.Quantity
            });
        }

        return items;
    }











    private static List<CartItem> MergeServerCartWithLocalItems(
        IReadOnlyList<CartItem> serverItems,
        IReadOnlyList<CartItem> localItems,
        Guid? deltaProductId,
        decimal addedQuantityDelta)
    {
        var merged = new List<CartItem>(serverItems.Count + localItems.Count);
        var indexByProduct = new Dictionary<Guid, CartItem>();

        foreach (var serverItem in serverItems)
        {
            if (indexByProduct.TryAdd(serverItem.ProductId, serverItem))
                merged.Add(serverItem);
        }

        foreach (var localItem in localItems)
        {
            if (localItem.ProductId == deltaProductId)
            {
                if (indexByProduct.TryGetValue(localItem.ProductId, out var serverLine))
                {


                    serverLine.Quantity = SaturatingMath.Add(serverLine.Quantity, addedQuantityDelta);
                }
                else
                {
                    indexByProduct[localItem.ProductId] = localItem;
                    merged.Add(localItem);
                }
            }
            else if (!indexByProduct.ContainsKey(localItem.ProductId))
            {



                indexByProduct[localItem.ProductId] = localItem;
                merged.Add(localItem);
            }
        }

        return merged;
    }



    private void ReplaceItems(IEnumerable<CartItem> items)
    {
        MutableItems.Clear();
        MutableItems.AddRange(items);
    }

    protected override async Task PersistAsync()
    {
        if (string.IsNullOrEmpty(_subdomain))
            return;

        if (MutableItems.Count == 0)
        {
            await Storage.RemoveItemAsync(StorageKey);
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
                Quantity = i.Quantity,
                Stock = i.Stock
            }).ToList()
        };

        await Storage.SetItemAsync(StorageKey, JsonSerializer.Serialize(data));
    }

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
        public decimal? Stock { get; set; }
    }
}
