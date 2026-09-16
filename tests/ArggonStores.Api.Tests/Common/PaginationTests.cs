using ArggonStores.Application.Common;

namespace ArggonStores.Tests.Common;

public class PaginationTests
{
    [Theory]
    [InlineData(1, 20, 1, 20)]
    [InlineData(0, 0, 1, 20)]
    [InlineData(-3, -5, 1, 20)]
    [InlineData(2, 25, 2, 25)]
    [InlineData(5, 200, 5, 100)]
    [InlineData(1, 0, 1, 20)]
    [InlineData(0, 50, 1, 50)]
    public void Normalize_AppliesFloorAndClamp(int page, int pageSize, int expectedPage, int expectedPageSize)
    {
        var (resultPage, resultPageSize) = Pagination.Normalize(page, pageSize);

        Assert.Equal(expectedPage, resultPage);
        Assert.Equal(expectedPageSize, resultPageSize);
    }

    [Fact]
    public void Normalize_ClampsPageSizeToMinimumOfOne()
    {
        var (_, pageSize) = Pagination.Normalize(1, -100);

        Assert.Equal(Pagination.DefaultPageSize, pageSize);
    }

    [Fact]
    public void Normalize_DefaultsToTwentyWhenNonPositivePageSizeProvided()
    {
        var (_, pageSize) = Pagination.Normalize(1, 0);

        Assert.Equal(20, pageSize);
    }

    // bug-issue-82: page must have an upper bound so SKIP offsets cannot overflow.
    [Theory]
    [InlineData(2147483647)]
    [InlineData(999999)]
    [InlineData(10_001)]
    public void Normalize_ClampsPageToMaximum(int page)
    {
        var (resultPage, _) = Pagination.Normalize(page, 20);

        Assert.Equal(Pagination.MaxPage, resultPage);
    }

    [Fact]
    public void Normalize_KeepsPageAtUpperBound()
    {
        var (resultPage, _) = Pagination.Normalize(Pagination.MaxPage, 20);

        Assert.Equal(Pagination.MaxPage, resultPage);
    }

    [Fact]
    public void ToSkip_HandlesIntMaxPageWithoutOverflow()
    {
        var skip = Pagination.ToSkip(2147483647, 100);

        Assert.True(skip >= 0);
        Assert.Equal((Pagination.MaxPage - 1) * 100, skip);
    }

    [Fact]
    public void ToSkip_MatchesArithmeticForSaneInputs()
    {
        Assert.Equal(20, Pagination.ToSkip(2, 20));
        Assert.Equal(0, Pagination.ToSkip(1, 24));
        Assert.Equal(0, Pagination.ToSkip(0, 24));
        Assert.Equal((Pagination.MaxPage - 1) * Pagination.MaxPageSize, Pagination.ToSkip(Pagination.MaxPage, Pagination.MaxPageSize));
    }
}
