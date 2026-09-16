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
    /// Maximum allowed page number (bug-issue-82). Caps the deepest page so that
    /// <c>(page - 1) * pageSize</c> can never overflow <see cref="int"/> — a
    /// request like <c>page=2147483647</c> used to overflow into a negative
    /// OFFSET and fail with a 500. 10_000 pages at the 100-item page size
    /// already covers 1M rows of offset, far beyond any real catalog.
    /// </summary>
    public const int MaxPage = 10_000;

    /// <summary>
    /// Normalizes the requested page and page size. The page is clamped to
    /// <c>1..MaxPage</c> and the page size is clamped to <c>1..100</c>,
    /// defaulting to 20 when a non-positive value is supplied.
    /// </summary>
    /// <returns>A tuple with the normalized <c>(page, pageSize)</c>.</returns>
    public static (int Page, int PageSize) Normalize(int page, int pageSize)
    {
        var normalizedPage = Math.Clamp(page, 1, MaxPage);
        var normalizedPageSize = pageSize <= 0 ? DefaultPageSize : Math.Clamp(pageSize, 1, MaxPageSize);
        return (normalizedPage, normalizedPageSize);
    }

    /// <summary>
    /// Computes the SKIP offset for a page/pageSize pair without <see cref="int"/>
    /// overflow (bug-issue-82). The multiplication is done in <see cref="long"/>
    /// and the inputs are clamped to the shared bounds, so hostile values like
    /// <c>page=int.MaxValue</c> still yield a valid, non-negative offset.
    /// </summary>
    public static int ToSkip(int page, int pageSize)
    {
        var normalizedPage = Math.Clamp(page, 1, MaxPage);
        var normalizedPageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var skip = (long)(normalizedPage - 1) * normalizedPageSize;
        return (int)Math.Min(skip, int.MaxValue);
    }
}
