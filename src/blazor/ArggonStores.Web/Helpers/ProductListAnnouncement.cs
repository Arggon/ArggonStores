using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Helpers;

/// <summary>
/// Composes the product-list live-region announcement for the storefront
/// (task-issue-10, extracted verbatim from <c>Storefront.LoadProducts</c> so the
/// wording logic is unit-testable without rendering the page). All user-facing
/// filter announcements MUST go through <see cref="BuildProductListAnnouncement"/> —
/// do not reassemble the copy inline.
/// </summary>
public static class ProductListAnnouncement
{
    /// <summary>
    /// Returns the text announced by the product-list live region after a catalog
    /// load. Pure function of its inputs; the wording is pinned by the bUnit
    /// page tests (task-issue-54 search precedence, design D3 category naming)
    /// and by <c>ProductListAnnouncementTests</c>:
    /// <list type="bullet">
    /// <item>active search: "Mostrando resultados para '{term}' ({count})."</item>
    /// <item>no filter: "Mostrando todos los productos ({count})."</item>
    /// <item>filter whose id has no category (defensive fallback): "Productos filtrados por categoría ({count})."</item>
    /// <item>named category: "{count} {producto|productos} en la categoría {name}." (noun agrees with the count)</item>
    /// </list>
    /// Search takes precedence over the category wording (task-issue-54): an
    /// active search must never read as "todos los productos", and the displayed
    /// term is trimmed even though the query itself is sent untrimmed.
    /// </summary>
    /// <remarks>
    /// Accepted behavior (task-issue-10 review note): two categories sharing the
    /// same name (distinct ids) produce identical text for the same count, so a
    /// switch between them would not be re-announced by assistive technology
    /// (WCAG 4.1.3 relies on text change). Disambiguating (e.g. an id suffix)
    /// was rejected to keep the copy user-facing; duplicate category names are a
    /// data-quality problem the store can avoid at authoring time.
    /// </remarks>
    public static string BuildProductListAnnouncement(
        int productCount,
        string? searchTerm,
        Guid? selectedCategoryId,
        IReadOnlyList<StorefrontCategoryDto> categories)
    {
        // task-issue-54: an active search must not read as "todos los productos" —
        // search takes precedence over the category wording so the announcement
        // always names the search context; "todos los productos" is reserved for
        // the unfiltered catalog.
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            return $"Mostrando resultados para '{searchTerm.Trim()}' ({productCount}).";
        }

        if (selectedCategoryId is null)
        {
            return $"Mostrando todos los productos ({productCount}).";
        }

        // Design D3: the filtered announcement names the category (resolved from
        // the already-loaded category list by selectedCategoryId) so the text
        // differs on every filter change even when the product count does not.
        // The generic wording is a defensive fallback — currently unreachable,
        // since selectedCategoryId can only come from rendered chips — kept so a
        // future id source (e.g. a URL param) can never announce an empty name.
        var categoryName = categories.FirstOrDefault(c => c.Id == selectedCategoryId)?.Name;
        if (categoryName is null)
        {
            return $"Productos filtrados por categoría ({productCount}).";
        }

        // Count agrees with the noun ("1 producto", "2 productos") — the region is
        // read verbatim by assistive technology.
        var productWord = productCount == 1 ? "producto" : "productos";
        return $"{productCount} {productWord} en la categoría {categoryName}.";
    }
}
