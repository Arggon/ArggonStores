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

    string BannerIcon { get; }

    string BannerSeverity { get; }

    string BannerRole { get; }

    string BillingCtaHref { get; }
    string BillingCtaLabel { get; }





    event Action? OnChange;

    Task EnsureLoadedAsync(CancellationToken cancellationToken = default);


    void Invalidate();






    Task RefreshAfterAccessDeniedAsync(CancellationToken cancellationToken = default);
}
