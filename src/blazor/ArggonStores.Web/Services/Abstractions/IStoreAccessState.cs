namespace ArggonStores.Web.Services.Abstractions;

public interface IStoreAccessState
{
    bool Loaded { get; }
    bool SubscriptionsEnabled { get; }
    string? Status { get; }
    string? AccessMode { get; }
    bool CanMutateCatalog { get; }
    bool CanCreatePosSale { get; }
    bool CanStaffCashierLogin { get; }
    bool CanBrowseStorefront { get; }
    bool CanUseBilling { get; }
    bool CanExport { get; }
    bool ShowAccessBanner { get; }
    string BannerText { get; }
    /// <summary>Material Symbols ligature for the banner icon (severity + text, not color alone).</summary>
    string BannerIcon { get; }
    /// <summary>"warning" or "error" — drives container chrome.</summary>
    string BannerSeverity { get; }
    /// <summary>"status" for soft states; "alert" for Suspended / Cancelled.</summary>
    string BannerRole { get; }
    /// <summary>CTA href for regularizing billing (/inventory/subscription — Mi suscripción).</summary>
    string BillingCtaHref { get; }
    string BillingCtaLabel { get; }

    /// <summary>
    /// Fired after caps are successfully (re)loaded so layouts/pages can re-render
    /// (banner, inert nav, /pos redirect) without a full page reload.
    /// </summary>
    event Action? OnChange;

    Task EnsureLoadedAsync(CancellationToken cancellationToken = default);

    /// <summary>Marks caps stale so the next <see cref="EnsureLoadedAsync"/> hits the API again.</summary>
    void Invalidate();

    /// <summary>
    /// #973 access invalidate-on-403: clear cached caps and reload <c>/api/billing/access</c>
    /// once (single-flight across concurrent 403s). Safe to call from ApiClient; failures
    /// keep the fail-open UI and never hide the original 403.
    /// </summary>
    Task RefreshAfterAccessDeniedAsync(CancellationToken cancellationToken = default);
}
