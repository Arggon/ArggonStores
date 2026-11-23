






namespace ArggonStores.Web.Tests.Common;

public class TestSuiteTimingTest
{
    [Fact]
    public void ModuleInitializer_RaisesBunitDefaultWaitTimeout()
    {
        Assert.True(
            Bunit.BunitContext.DefaultWaitTimeout >= TimeSpan.FromSeconds(15),
            $"BunitContext.DefaultWaitTimeout={Bunit.BunitContext.DefaultWaitTimeout}: the module " +
            "initializer in TestSuiteTiming must keep the assembly-wide bUnit wait default at or " +
            "above the 15s load-tolerant floor.");
    }
}
