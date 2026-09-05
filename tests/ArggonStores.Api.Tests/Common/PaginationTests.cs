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
}
