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
    Task EnsureLoadedAsync(CancellationToken cancellationToken = default);
    void Invalidate();
}
