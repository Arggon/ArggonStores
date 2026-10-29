using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public sealed class StoreAccessState : IStoreAccessState
{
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

    public string BannerText => Status switch
    {
        "ReadOnly" => "Tu tienda está en modo lectura — regularizá el pago para volver a editar.",
        "AwaitingPaymentMethod" => "Tu tienda está en solo facturación / gracia — regularizá el pago.",
        "Suspended" or "Cancelled" => "Tu tienda está suspendida — solo facturación, soporte y export.",
        "PastDue" => "Hay un pago pendiente — regularizá antes de que se restrinja el acceso.",
        _ => "Revisá el estado de tu suscripción en Facturación.",
    };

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
        }
        catch
        {
            // Fail open in UI only; API remains authoritative.
        }

        _loaded = true;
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
