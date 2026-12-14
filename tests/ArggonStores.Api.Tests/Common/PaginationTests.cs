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

    [Theory]
    [InlineData(0, 20)]
    [InlineData(-7, 20)]
    [InlineData(1, 1)]
    [InlineData(50, 50)]
    [InlineData(100, 100)]
    [InlineData(1000000, 100)]
    public void ClampSize_AppliesDefaultAndMaxBound(int pageSize, int expectedPageSize)
    {
        Assert.Equal(expectedPageSize, Pagination.ClampSize(pageSize));
    }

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

    [Theory]
    [InlineData(2, 0, Pagination.DefaultPageSize)]
    [InlineData(2, -5, Pagination.DefaultPageSize)]
    [InlineData(3, 0, Pagination.DefaultPageSize * 2)]
    public void ToSkip_UsesDefaultPageSizeWhenNonPositive(int page, int pageSize, int expectedSkip)
    {
        Assert.Equal(expectedSkip, Pagination.ToSkip(page, pageSize));
    }
}
