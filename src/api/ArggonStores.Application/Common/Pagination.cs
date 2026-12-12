namespace ArggonStores.Application.Common;

public static class Pagination
{
    public const int DefaultPageSize = 20;

    public const int MaxPageSize = 100;

    public const int MaxPage = 10_000;

    public static (int Page, int PageSize) Normalize(int page, int pageSize)
    {
        var normalizedPage = Math.Clamp(page, 1, MaxPage);
        return (normalizedPage, ClampSize(pageSize));
    }

    public static int ClampSize(int pageSize)
    {
        return pageSize <= 0 ? DefaultPageSize : Math.Clamp(pageSize, 1, MaxPageSize);
    }

    public static int ToSkip(int page, int pageSize)
    {
        var normalizedPage = Math.Clamp(page, 1, MaxPage);
        var normalizedPageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var skip = (long)(normalizedPage - 1) * normalizedPageSize;
        return (int)Math.Min(skip, int.MaxValue);
    }
}
