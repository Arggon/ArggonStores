using ArggonStores.Application.Export;

namespace ArggonStores.Tests.Export;

public class MerchantDataExportCapsTests
{
    private sealed record Row(Guid ParentId, int N);

    [Fact]
    public void TakeSection_SignalsTruncation()
    {
        var rows = Enumerable.Range(0, 3).Select(i => i).ToList();
        var (kept, truncated) = MerchantDataExportCaps.TakeSection(rows, 2);
        Assert.True(truncated);
        Assert.Equal(new[] { 0, 1 }, kept);
    }

    [Fact]
    public void CapChildren_DoesNotSplitParent_AndDropsIncompleteTrailingParent()
    {
        var p1 = Guid.Parse("10020000-0000-4000-8000-000000000001");
        var p2 = Guid.Parse("10020000-0000-4000-8000-000000000002");
        // max=3, Take(4): two of p1 + two of p2 → overflow shares p2 → drop p2
        var raw = new List<Row>
        {
            new(p1, 1), new(p1, 2), new(p2, 1), new(p2, 2),
        };
        var (kept, truncated) = MerchantDataExportCaps.CapChildrenAtParentBoundary(raw, r => r.ParentId, 3);
        Assert.True(truncated);
        Assert.All(kept, r => Assert.Equal(p1, r.ParentId));
        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void CapChildren_DropsSoleOversizedParentEntirely()
    {
        var p1 = Guid.Parse("10020000-0000-4000-8000-000000000001");
        var raw = Enumerable.Range(1, 4).Select(i => new Row(p1, i)).ToList();
        var (kept, truncated) = MerchantDataExportCaps.CapChildrenAtParentBoundary(raw, r => r.ParentId, 3);
        Assert.True(truncated);
        Assert.Empty(kept);
    }

    [Fact]
    public void CapChildren_NoTruncationWhenWithinCap()
    {
        var p1 = Guid.Parse("10020000-0000-4000-8000-000000000001");
        var raw = new List<Row> { new(p1, 1), new(p1, 2) };
        var (kept, truncated) = MerchantDataExportCaps.CapChildrenAtParentBoundary(raw, r => r.ParentId, 3);
        Assert.False(truncated);
        Assert.Equal(2, kept.Count);
    }
}
