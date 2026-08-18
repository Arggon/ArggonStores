namespace ArggonStores.Application.Common;

/// <summary>
/// Shared pagination normalization used across list endpoints and repository
/// query methods. Enforces a 1-based page and a bounded page size.
/// </summary>
public static class Pagination
{
    /// <summary>Default page size applied when none is provided.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>Maximum allowed page size.</summary>
    public const int MaxPageSize = 100;

    /// <summary>
    /// Normalizes the requested page and page size. The page is floored at 1 and
    /// the page size is clamped to <c>1..100</c>, defaulting to 20 when a
    /// non-positive value is supplied.
    /// </summary>
    /// <returns>A tuple with the normalized <c>(page, pageSize)</c>.</returns>
    public static (int Page, int PageSize) Normalize(int page, int pageSize)
    {
        var normalizedPage = Math.Max(page, 1);
        var normalizedPageSize = pageSize <= 0 ? DefaultPageSize : Math.Clamp(pageSize, 1, MaxPageSize);
        return (normalizedPage, normalizedPageSize);
    }
}
