namespace ArggonStores.Application.Export;

/// <summary>Section capping helpers: Take(max+1) signalling and whole-parent child cuts.</summary>
public static class MerchantDataExportCaps
{
    public static (List<T> Rows, bool Truncated) TakeSection<T>(IReadOnlyList<T> rowsIncludingOverflow, int max)
    {
        if (max < 0) throw new ArgumentOutOfRangeException(nameof(max));
        if (rowsIncludingOverflow.Count <= max)
            return (rowsIncludingOverflow.ToList(), false);
        return (rowsIncludingOverflow.Take(max).ToList(), true);
    }

    /// <summary>
    /// Keeps at most <paramref name="max"/> child rows without splitting a parent.
    /// Caller must load with Take(max+1) ordered by parent export order. When the
    /// overflow row shares a parent with the last window row, that parent is dropped
    /// so it is never half-exported.
    /// </summary>
    public static (List<T> Rows, bool Truncated) CapChildrenAtParentBoundary<T, TKey>(
        IReadOnlyList<T> rowsIncludingOverflow,
        Func<T, TKey> parentKey,
        int max)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(parentKey);
        if (max < 0) throw new ArgumentOutOfRangeException(nameof(max));

        if (rowsIncludingOverflow.Count <= max)
            return (rowsIncludingOverflow.ToList(), false);

        var window = rowsIncludingOverflow.Take(max).ToList();
        var overflowParent = parentKey(rowsIncludingOverflow[max]);
        if (window.Count > 0
            && EqualityComparer<TKey>.Default.Equals(parentKey(window[^1]), overflowParent))
        {
            var incomplete = overflowParent;
            window = window
                .Where(r => !EqualityComparer<TKey>.Default.Equals(parentKey(r), incomplete))
                .ToList();
        }

        var kept = new List<T>(window.Count);
        foreach (var group in window.GroupBy(parentKey))
        {
            var groupRows = group.ToList();
            if (kept.Count + groupRows.Count > max)
                return (kept, true);
            kept.AddRange(groupRows);
        }

        return (kept, true);
    }
}
