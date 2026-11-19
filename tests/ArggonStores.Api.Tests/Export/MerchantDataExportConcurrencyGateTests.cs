using ArggonStores.Application.Export;

namespace ArggonStores.Tests.Export;

public class MerchantDataExportConcurrencyGateTests
{
    [Fact]
    public void TryEnter_ThirdCallerFails_WhenMaxIsTwo()
    {
        var gate = new MerchantDataExportConcurrencyGate(maxConcurrent: 2);
        Assert.True(gate.TryEnter(out var a));
        Assert.True(gate.TryEnter(out var b));
        Assert.False(gate.TryEnter(out var c));
        Assert.Null(c);
        a!.Dispose();
        Assert.True(gate.TryEnter(out var d));
        b!.Dispose();
        d!.Dispose();
    }
}
