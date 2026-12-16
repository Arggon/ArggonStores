using Clean.Api;
using Clean.Domain;
using Xunit;

namespace Clean.Tests;

public class AllocationBudgetTests
{
    private const long ReportAllocationBudgetBytes = 64 * 1024;

    [Fact]
    public void BuildReport_stays_within_allocation_budget()
    {
        var service = new ReportService();
        var orders = new List<Order>
        {
            new() { Id = Guid.NewGuid(), CustomerName = "Ada", Total = 42m }
        };

        _ = service.BuildReport(orders);

        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = service.BuildReport(orders);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(
            allocated <= ReportAllocationBudgetBytes,
            $"BuildReport allocated {allocated} bytes; budget is {ReportAllocationBudgetBytes} bytes.");
    }
}
