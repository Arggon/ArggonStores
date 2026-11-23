using System.Globalization;
using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components.Storefront;












public partial class StorefrontCartAside : ComponentBase, IDisposable
{
    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private ICustomerSessionState CustomerSession { get; set; } = default!;









    [Parameter]
    public TimeProvider? TimeProvider { get; set; }


    [Parameter]
    public string? CurrencySymbol { get; set; }


    [Parameter]
    public string? AccountsBaseUrl { get; set; }







    [Parameter]
    public Func<Shared.Cart.CartItem, string?>? CategoryLookup { get; set; }



    [Parameter]
    public bool ShowCheckoutForm { get; set; }


    [Parameter]
    public EventCallback OnCheckout { get; set; }


    [Parameter]
    public RenderFragment? CheckoutForm { get; set; }





    private string liveStatusMessage = string.Empty;
    private string liveAlertMessage = string.Empty;



    private Guid? liveAlertProductId;
    private int lastSeenItemCount;
    private Dictionary<Guid, CartLineError> lastSeenLineErrors = new();

    protected override void OnInitialized()
    {


        lastSeenItemCount = CartState.Items.Count;
        lastSeenLineErrors = new Dictionary<Guid, CartLineError>(CartState.LineErrors);



        if (CartState.PendingUndo is { } pendingUndo)
        {
            liveStatusMessage = $"{pendingUndo.ProductName} eliminado del carrito. Deshacer disponible.";
            RestartUndoTimer();
        }



        CartState.OnChange += HandleCartStateChanged;
        CartState.OnPendingUndoChanged += HandlePendingUndoChanged;
        CustomerSession.OnChange += HandleCustomerSessionChanged;
    }

    private void HandleCartStateChanged()
    {
        var errors = new Dictionary<Guid, CartLineError>(CartState.LineErrors);



        var (statusMessage, alertMessage, alertProductId) = CartLiveRegionAnnouncer.ComputeLiveMessages(
            lastSeenItemCount,
            lastSeenLineErrors,
            CartState.Items.Count,
            errors);








        if (alertMessage.Length > 0)
        {
            liveAlertMessage = alertMessage;
            liveAlertProductId = alertProductId;
        }
        else if (liveAlertProductId is { } announcedProductId && !errors.ContainsKey(announcedProductId))
        {





            liveAlertMessage = string.Empty;
            liveAlertProductId = null;
        }


        if (statusMessage.Length > 0)
            liveStatusMessage = statusMessage;

        lastSeenItemCount = CartState.Items.Count;
        lastSeenLineErrors = errors;



        _ = InvokeAsync(StateHasChanged);
    }



    private void HandleCustomerSessionChanged()
        => _ = InvokeAsync(StateHasChanged);






    private static readonly TimeSpan UndoOfferTimeout = TimeSpan.FromSeconds(8);

    private CancellationTokenSource? _undoTimerCts;




    private StorefrontRemovedLineSnapshot? _timerOffer;

    private bool _disposed;

    private void HandlePendingUndoChanged()
    {
        if (CartState.PendingUndo is { } undo)
        {
            liveStatusMessage = $"{undo.ProductName} eliminado del carrito. Deshacer disponible.";
            RestartUndoTimer();
        }
        else
        {
            CancelUndoTimer();
        }

        _ = InvokeAsync(StateHasChanged);
    }




    private void RestartUndoTimer()
    {
        CancelUndoTimer();


        if (CartState.PendingUndo is not { } offer)
            return;

        _timerOffer = offer;
        var cts = new CancellationTokenSource();
        _undoTimerCts = cts;
        _ = RunUndoTimerAsync(cts.Token);
    }

    private async Task RunUndoTimerAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(UndoOfferTimeout, TimeProvider ?? TimeProvider.System, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (_disposed)
            return;

        await InvokeAsync(() =>
        {
            if (!_disposed && _timerOffer is { } offer)
                CartState.DismissPendingUndo(offer);
        });
    }

    private void CancelUndoTimer()
    {
        if (_undoTimerCts is null)
            return;
        _undoTimerCts.Cancel();
        _undoTimerCts.Dispose();
        _undoTimerCts = null;
    }

    private Task HandleUndoRemove()
    {
        CancelUndoTimer();
        return CartState.UndoRemoveAsync();
    }

    private void HandleDismissPendingUndo()
    {
        CancelUndoTimer();
        CartState.DismissPendingUndo();
    }

    private string CustomerFirstName => CustomerSession.Customer?.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var first, ..] ? first : (CustomerSession.Customer?.FullName ?? string.Empty);






    private Task HandleLineQuantityChanged((Guid ProductId, decimal Quantity) change)
        => CartState.UpdateQuantity(change.ProductId, change.Quantity);

    private Task HandleRemoveLineItem(Shared.Cart.CartItem item)
        => CartState.RemoveItem(item.ProductId);




    private Task HandleAdjustLineError(Guid productId)
        => CartState.ApplyServerQuantity(productId);






    private static readonly TimeSpan RetrySyncCooldown = TimeSpan.FromSeconds(1.5);







    private DateTimeOffset _lastRetrySyncAttemptUtc;




    private Task HandleCartRetrySync()
    {
        if (CartState.IsSyncing)
            return Task.CompletedTask;

        var now = (TimeProvider ?? TimeProvider.System).GetUtcNow();
        if (now - _lastRetrySyncAttemptUtc < RetrySyncCooldown)
            return Task.CompletedTask;

        _lastRetrySyncAttemptUtc = now;
        return CartState.SyncCartWithServer();
    }








    private IReadOnlyList<(decimal Rate, decimal Tax)> TaxBreakdown
        => CartState.Items
            .GroupBy(i => i.TaxRate)
            .Select(g => (Rate: g.Key, Raw: g.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate)))
            .OrderBy(g => g.Rate)
            .ToList() is { Count: > 1 } groups
        ? DistributeResidual(groups, CartState.GetTaxTotal())
        : Array.Empty<(decimal, decimal)>();

    private static IReadOnlyList<(decimal Rate, decimal Tax)> DistributeResidual(
        List<(decimal Rate, decimal Raw)> groups, decimal taxTotal)
    {
        var rounded = groups
            .Select(g => (g.Rate, Tax: Math.Round(g.Raw, 2, MidpointRounding.AwayFromZero)))
            .ToList();
        var residual = taxTotal - rounded.Sum(r => r.Tax);
        if (residual != 0m)
            rounded[^1] = (rounded[^1].Rate, rounded[^1].Tax + residual);
        return rounded;
    }




    private bool HasInvalidTaxRates
        => CartState.Items.Any(i => !TaxRateSemantics.IsValidFraction(i.TaxRate));



    private static string FormatRate(decimal rate)
        => TaxRateSemantics.PercentFromFraction(rate).ToString("0.###", CultureInfo.InvariantCulture);

    private void HandleCheckout() => OnCheckout.InvokeAsync();

    public void Dispose()
    {
        _disposed = true;
        CancelUndoTimer();
        CartState.OnChange -= HandleCartStateChanged;
        CartState.OnPendingUndoChanged -= HandlePendingUndoChanged;
        CustomerSession.OnChange -= HandleCustomerSessionChanged;
    }
}
