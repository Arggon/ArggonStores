// bug-webtests-full-suite-flakes-under-load — guard for TestSuiteTiming.
// The module initializer raises bUnit's assembly-wide wait default (1s out of the
// box) to the load-tolerant floor every WaitForAssertion/WaitForState/WaitForElement
// call site in this project relies on. If the initializer is removed, renamed away,
// or a bUnit upgrade changes the default's semantics, this fails loudly instead of
// silently re-arming the full-suite flake family (which failed exactly at the 1s
// default under machine load, always green in isolation).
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
