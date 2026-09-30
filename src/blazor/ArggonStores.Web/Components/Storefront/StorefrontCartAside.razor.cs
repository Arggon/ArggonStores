using System.Globalization;
using Microsoft.AspNetCore.Components;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components.Storefront;

/// <summary>
/// Storefront cart aside (OpenSpec refactor-storefront-checkout-extraction, design
/// D4): layout container — header with badge, live region
/// (<see cref="StorefrontCartLiveRegion"/>), cart lines
/// (<see cref="StorefrontCartLines"/>, extracted by issue #43), totals, and the
/// "Finalizar Compra" trigger. The component subscribes to the cart state
/// container itself so cart events re-render only this subtree instead of the
/// whole page, and MUST unsubscribe in <see cref="Dispose"/> (classic WASM leak
/// otherwise). Parent → child state is passed as explicit parameters (design D1,
/// no CascadingValue); child → parent is <see cref="EventCallback"/> only.
/// </summary>
public partial class StorefrontCartAside : ComponentBase, IDisposable
{
    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private ICustomerSessionState CustomerSession { get; set; } = default!;

    /// <summary>
    /// Clock for the undo-offer expiry timer (task-issue-28) and the cart-retry
    /// cooldown (task-issue-29). Optional parameter so tests can drive both
    /// windows with a FakeTimeProvider; unset it falls back to
    /// <see cref="TimeProvider.System"/> (production DI registers that singleton,
    /// but a required [Inject] here would break bUnit suites that render this aside
    /// without the registration).
    /// </summary>
    [Parameter]
    public TimeProvider? TimeProvider { get; set; }

    /// <summary>Store-configured currency symbol; FormatMoney falls back to "$".</summary>
    [Parameter]
    public string? CurrencySymbol { get; set; }

    /// <summary>Central accounts host base URL; the customer/guest blocks hide when unset.</summary>
    [Parameter]
    public string? AccountsBaseUrl { get; set; }

    /// <summary>
    /// Resolves a cart line's category name for its emoji; forwarded to
    /// <see cref="StorefrontCartLines"/>. The catalog lives on the page, so the
    /// page supplies the lookup; null falls back to name-only matching in
    /// ProductEmoji.
    /// </summary>
    [Parameter]
    public Func<Shared.Cart.CartItem, string?>? CategoryLookup { get; set; }

    /// <summary>Whether the checkout form (supplied as <see cref="CheckoutForm"/>)
    /// replaces the trigger button.</summary>
    [Parameter]
    public bool ShowCheckoutForm { get; set; }

    /// <summary>Raised when the shopper clicks "Finalizar Compra"; the page reveals the form.</summary>
    [Parameter]
    public EventCallback OnCheckout { get; set; }

    /// <summary>The checkout form (StorefrontCheckout), rendered in place of the trigger.</summary>
    [Parameter]
    public RenderFragment? CheckoutForm { get; set; }

    // Cart live region (task 3.2): messages live outside the line collection with a
    // stable key, always rendered (empty on first render). Handlers fill them from
    // state transitions before rerendering: line errors announce assertively
    // (role="alert"), removals/quantity updates politely (role="status").
    private string liveStatusMessage = string.Empty;
    private string liveAlertMessage = string.Empty;
    // The line the alert channel currently announces. An empty alert message means
    // "nothing new to announce", not "say nothing anymore": the announcement stays
    // until that specific error is resolved (see HandleCartStateChanged).
    private Guid? liveAlertProductId;
    private int lastSeenItemCount;
    private Dictionary<Guid, CartLineError> lastSeenLineErrors = new();

    protected override void OnInitialized()
    {
        // Seed the live-region baselines with the state as of the first render, so the
        // first OnChange can diff against it (e.g. a removal from 1 → 0 lines).
        lastSeenItemCount = CartState.Items.Count;
        lastSeenLineErrors = new Dictionary<Guid, CartLineError>(CartState.LineErrors);

        // Undo bar: a snapshot can already be pending at mount (e.g. the page
        // re-rendered the aside after a removal); treat it like a fresh offer.
        if (CartState.PendingUndo is { } pendingUndo)
        {
            liveStatusMessage = $"{pendingUndo.ProductName} eliminado del carrito. Deshacer disponible.";
            RestartUndoTimer();
        }

        // Design D4: the aside owns its subscriptions so cart (and live-region feed)
        // events re-render only this subtree. Every one is matched in Dispose.
        CartState.OnChange += HandleCartStateChanged;
        CartState.OnPendingUndoChanged += HandlePendingUndoChanged;
        CustomerSession.OnChange += HandleCustomerSessionChanged;
    }

    private void HandleCartStateChanged()
    {
        var errors = new Dictionary<Guid, CartLineError>(CartState.LineErrors);

        // Task 4.1: pure diff helper — errors are compared by identity AND content,
        // and an unchanged count with unchanged errors announces nothing new.
        var (statusMessage, alertMessage, alertProductId) = CartLiveRegionAnnouncer.ComputeLiveMessages(
            lastSeenItemCount,
            lastSeenLineErrors,
            CartState.Items.Count,
            errors);

        // Both channels are sticky, and for the same reason: OnChange fires several
        // times per user action (the optimistic mutation, SetSyncing(true), the sync's
        // SetSyncing(false) and the post-response settle), but only the first of
        // those transitions carries the new error — the rest announce nothing. Writing
        // the alert unconditionally therefore blanked the rejection the component had
        // just published, usually within the same render batch, so it was never
        // observed at all (bug-cart-stock-rejection-not-announced).
        if (alertMessage.Length > 0)
        {
            liveAlertMessage = alertMessage;
            liveAlertProductId = alertProductId;
        }
        else if (liveAlertProductId is { } announcedProductId && !errors.ContainsKey(announcedProductId))
        {
            // The announced error is resolved (adjust, remove or a re-synced line):
            // blank the span so a repeat of the SAME message is a live-region change
            // again and assistive technology announces it a second time. A live region
            // only speaks when its content changes, so keeping a resolved message
            // would leave the next occurrence silent.
            liveAlertMessage = string.Empty;
            liveAlertProductId = null;
        }

        // Empty status means "no new announcement": leave the prior polite message.
        if (statusMessage.Length > 0)
            liveStatusMessage = statusMessage;

        lastSeenItemCount = CartState.Items.Count;
        lastSeenLineErrors = errors;

        // Deferred: OnChange can fire synchronously from within an event handler /
        // mutation already in progress, and a nested StateHasChanged there throws.
        _ = InvokeAsync(StateHasChanged);
    }

    // A mid-session login flips the greeting/guest blocks (e.g. login on the accounts
    // host, then return); the page separately rebinds the cart.
    private void HandleCustomerSessionChanged()
        => _ = InvokeAsync(StateHasChanged);

    // Undo bar (OpenSpec add-storefront-cart-line-remove-undo, tasks 2.2/2.3): the
    // state container owns the snapshot lifecycle (newer removals replace it, other
    // mutations clear it) and fires OnPendingUndoChanged for both directions. Here we
    // only (a) announce the offer politely with the product name and (b) run the
    // >=8s expiry timer; the bar hides whenever PendingUndo becomes null.
    private static readonly TimeSpan UndoOfferTimeout = TimeSpan.FromSeconds(8);

    private CancellationTokenSource? _undoTimerCts;

    // The offer the currently-armed timer is for (task-issue-28): captured at arm
    // time and handed to the state's identity-gated dismissal on expiry, so a stale
    // expiry can never discard a NEWER offer that replaced it while the delay ran.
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

    // Timer expiry (design D4, task-issue-28): one CTS per offer; cancelling on
    // replace/dispose. The dismissal itself is gated on offer identity inside the
    // state container — this component only captures which offer the timer is for.
    private void RestartUndoTimer()
    {
        CancelUndoTimer();
        // Capture the offer THIS timer is armed for (task-issue-28). Null-safe: a
        // mounted aside can see the offer vanish between the caller's check and here.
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

    // Cart line intents (issue #263, task 3.1; extracted into
    // StorefrontCartLines by issue #43): the child is purely presentational and
    // raises EventCallbacks — the stepper's Max already clamps to available stock
    // (line Stock, captured from the product at add time); UpdateQuantity in
    // StorefrontCartState removes the line when the quantity reaches zero.
    private Task HandleLineQuantityChanged((Guid ProductId, decimal Quantity) change)
        => CartState.UpdateQuantity(change.ProductId, change.Quantity);

    private Task HandleRemoveLineItem(Shared.Cart.CartItem item)
        => CartState.RemoveItem(item.ProductId);

    // Per-line error banner (task 3.1): "Ajustar a cantidad disponible" applies the
    // server-known quantity (the state falls back to the local stock) and clears the
    // error; "Eliminar artículo" delegates to the ordinary remove path.
    private Task HandleAdjustLineError(Guid productId)
        => CartState.ApplyServerQuantity(productId);

    // Cart-level retry guard (OpenSpec disable-cart-retry-sync-button, design D2/D3):
    // the disabled attribute alone is bypassable via devtools, so the handler drops
    // activations while a sync is in flight; a leading-edge cooldown (~1.5s from the
    // last attempt) also absorbs accidental double-clicks right after a sync. The
    // mutation gate serializes, but does not throttle — this is the throttle.
    private static readonly TimeSpan RetrySyncCooldown = TimeSpan.FromSeconds(1.5);

    // Last-attempt stamp read from the injected <see cref="TimeProvider"/>
    // (task-issue-29): two reads of the same clock keep the window testable with
    // a FakeTimeProvider — no direct DateTime.UtcNow, no reflection in tests.
    // TimeProvider was chosen over Environment.TickCount64/Stopwatch to keep a
    // single time abstraction consistent with the undo timer and the state's
    // rate-limit backoff (which also advance under the same fake in tests).
    private DateTimeOffset _lastRetrySyncAttemptUtc;

    // Cart-level error banner ("Generic sync failure"): "Reintentar" re-runs the
    // public gated sync; a successful sync clears CartError inside the state, so no
    // extra clearing logic belongs here.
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

    // Per-rate IVA breakdown (issue #77): cart lines carry their own TaxRate, so the
    // breakdown is grouped client-side from exactly the amounts GetTaxTotal() sums
    // (UnitPrice * Quantity * TaxRate) — no tax math is recomputed. Rendered only when
    // more than one distinct rate is present; a single rate keeps the simple "IVA" row.
    // Each group's raw sum is rounded with the same convention as RoundMoney in
    // CartStateBase (2dp, AwayFromZero) and the last group absorbs the residual so the
    // displayed rows sum exactly to GetTaxTotal().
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

    // Out-of-range rates are legacy data (bug-product-form-tax-rate-percent-trap):
    // the tax rows still compute from the stored value, so flag them instead of
    // letting a 1000% rate render as if it were a legitimate tax line.
    private bool HasInvalidTaxRates
        => CartState.Items.Any(i => !TaxRateSemantics.IsValidFraction(i.TaxRate));

    // "0.13" → "13": rate labels use the integer percent (rates are stored as
    // fractions); "0.105"-style rates keep their decimals via the invariant "0.###".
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
