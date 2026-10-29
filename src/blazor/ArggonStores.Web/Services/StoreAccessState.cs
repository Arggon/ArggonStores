using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public sealed class StoreAccessState : IStoreAccessState
{
    // #1020 Subscription page is not on origin/dev yet; store-settings holds MP connect.
    public const string DefaultBillingCtaHref = "/inventory/store-settings";

    private readonly IApiClient _api;
    private readonly IAuthState _authState;
    private bool _loaded;

    public StoreAccessState(IApiClient api, IAuthState authState)
    {
        _api = api;
        _authState = authState;
    }

    public bool Loaded => _loaded;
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
    public string BillingCtaLabel => "Ir a Configuración";

    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_loaded || !_authState.IsAuthenticated)
            return;

        try
        {
            var dto = await _api.GetAsync<AccessDto>("/api/billing/access", cancellationToken);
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

            _loaded = true;
        }
        catch
        {
            // Fail open in UI only; API remains authoritative.
            // L3: do not mark loaded on failure so a later EnsureLoadedAsync can retry.
        }
    }

    public void Invalidate() => _loaded = false;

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
