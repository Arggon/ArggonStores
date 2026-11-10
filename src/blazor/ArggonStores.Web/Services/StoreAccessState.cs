using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Services;

public sealed class StoreAccessState : IStoreAccessState
{
    // #1020 Mi suscripción (Facturación / rights) — recovery CTA for restricted stores.
    public const string DefaultBillingCtaHref = "/inventory/subscription";

    private readonly IApiClient _api;
    private readonly IAuthState _authState;
    private readonly ILogger _logger;
    private readonly object _gate = new();

    // Generation bumps on Invalidate so an in-flight load cannot mark a superseded snapshot as current.
    private int _generation;
    private int _loadedGeneration = -1;
    private Task? _loadTask;
    private Task? _deniedRefreshTask;

    public StoreAccessState(IApiClient api, IAuthState authState, ILogger<StoreAccessState>? logger = null)
    {
        _api = api;
        _authState = authState;
        _logger = logger ?? NullLogger<StoreAccessState>.Instance;
    }

    public bool Loaded
    {
        get
        {
            lock (_gate)
                return _loadedGeneration == _generation;
        }
    }

    public bool SubscriptionsEnabled { get; private set; }
    public string? Status { get; private set; }
    public string? AccessMode { get; private set; }
    public bool CanMutateCatalog { get; private set; } = true;
    public bool CanCreatePosSale { get; private set; } = true;
    public bool CanStaffCashierLogin { get; private set; } = true;
    public bool CanBrowseStorefront { get; private set; } = true;
    public bool CanUseBilling { get; private set; } = true;
    public bool CanExport { get; private set; } = true;

    public bool ShowAccessBanner =>
        SubscriptionsEnabled
        && Status is "ReadOnly" or "AwaitingPaymentMethod" or "Suspended" or "Cancelled" or "PastDue";

    public string BannerText => (Status, AccessMode) switch
    {
        ("ReadOnly", _) =>
            "Tu tienda está en solo lectura — regularizá el pago para volver a editar.",
        ("AwaitingPaymentMethod", "BillingOnly") =>
            "Tu tienda está en solo facturación, soporte y exportación hasta verificar el primer cobro.",
        ("AwaitingPaymentMethod", _) =>
            "Tu prueba terminó — conectá un medio de pago. Todavía tenés acceso; después pasás a solo lectura.",
        ("Suspended", _) =>
            "Tu tienda está suspendida: no está visible para compradores. Podés iniciar sesión y exportar. Conservamos la cuenta 90 días; aviso ≥7 días antes del borrado.",
        ("Cancelled", _) =>
            "Tu suscripción está cancelada. Podés iniciar sesión y exportar tus datos, o reactivar con un medio de pago.",
        ("PastDue", _) =>
            "Hay un pago pendiente — regularizá antes de que se restrinja el acceso.",
        _ => "Revisá el estado de tu suscripción.",
    };

    public string BannerIcon => Status switch
    {
        "PastDue" or "AwaitingPaymentMethod" => "warning",
        "ReadOnly" => "lock",
        "Suspended" => "block",
        "Cancelled" => "cancel",
        _ => "info",
    };

    public string BannerSeverity => Status switch
    {
        "PastDue" or "AwaitingPaymentMethod" => "warning",
        "ReadOnly" or "Suspended" or "Cancelled" => "error",
        _ => "warning",
    };

    public string BannerRole => Status is "Suspended" or "Cancelled" ? "alert" : "status";

    public string BillingCtaHref => DefaultBillingCtaHref;
    public string BillingCtaLabel => "Ir a Facturación";

    public event Action? OnChange;

    public Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (!_authState.IsAuthenticated)
            return Task.CompletedTask;

        lock (_gate)
        {
            if (_loadedGeneration == _generation)
                return Task.CompletedTask;

            if (_loadTask is { IsCompleted: false })
                return _loadTask;

            var generation = _generation;
            var task = LoadCoreAsync(generation, cancellationToken);
            _loadTask = task;
            return task;
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _generation++;
            // Drop the parked handle so the next EnsureLoaded starts a fresh fetch.
            // An in-flight LoadCoreAsync still completes but will not publish a superseded generation.
            _loadTask = null;
        }
    }

    public Task RefreshAfterAccessDeniedAsync(CancellationToken cancellationToken = default)
    {
        if (!_authState.IsAuthenticated)
            return Task.CompletedTask;

        lock (_gate)
        {
            // Join an in-flight denied-refresh so concurrent 403s share one Invalidate + one GET.
            if (_deniedRefreshTask is { IsCompleted: false })
                return _deniedRefreshTask;

            // Bump generation once for this flight (do not call Invalidate() per caller —
            // that would supersede the in-flight load and leave Loaded=false).
            _generation++;
            _loadTask = null;

            var task = RefreshDeniedCoreAsync(cancellationToken);
            _deniedRefreshTask = task;
            return task;
        }
    }

    private async Task RefreshDeniedCoreAsync(CancellationToken cancellationToken)
    {
        try
        {
            await EnsureLoadedAsync(cancellationToken);
        }
        finally
        {
            lock (_gate)
            {
                if (_deniedRefreshTask?.IsCompleted == true)
                    _deniedRefreshTask = null;
            }
        }
    }

    private async Task LoadCoreAsync(int generation, CancellationToken cancellationToken)
    {
        try
        {
            var dto = await _api.GetAsync<AccessDto>("/api/billing/access", cancellationToken);

            lock (_gate)
            {
                if (generation != _generation)
                    return; // superseded by Invalidate while in flight

                SubscriptionsEnabled = dto.SubscriptionsEnabled;
                Status = dto.Status;
                AccessMode = dto.AccessMode;
                if (dto.Capabilities is { } c)
                {
                    CanMutateCatalog = c.CanMutateCatalog;
                    CanCreatePosSale = c.CanCreatePosSale;
                    CanStaffCashierLogin = c.CanStaffCashierLogin;
                    CanBrowseStorefront = c.CanBrowseStorefront;
                    CanUseBilling = c.CanUseBilling;
                    CanExport = c.CanExport;
                }

                _loadedGeneration = generation;
            }

            NotifyStateChanged();
        }
        catch
        {
            // Fail open in UI only; API remains authoritative.
            // L3: do not mark loaded on failure so a later EnsureLoadedAsync can retry.
        }
        finally
        {
            lock (_gate)
            {
                // Clear only a completed parked task. Invalidate may have nulled us already and
                // a newer load may be parked — do not wipe that newer handle.
                if (_loadTask?.IsCompleted == true)
                    _loadTask = null;
            }
        }
    }

    private void NotifyStateChanged() =>
        GuardedOnChange.Invoke(OnChange, _logger, nameof(StoreAccessState));

    private sealed class AccessDto
    {
        public bool SubscriptionsEnabled { get; set; }
        public string? Status { get; set; }
        public string? AccessMode { get; set; }
        public CapsDto? Capabilities { get; set; }
    }

    private sealed class CapsDto
    {
        public bool CanBrowseStorefront { get; set; }
        public bool CanMutateCatalog { get; set; }
        public bool CanCreatePosSale { get; set; }
        public bool CanUseBilling { get; set; }
        public bool CanUseSupport { get; set; }
        public bool CanExport { get; set; }
        public bool CanStaffCashierLogin { get; set; }
    }
}
