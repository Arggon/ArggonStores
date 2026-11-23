
















namespace ArggonStores.Web.Tests.Common;

internal static class TestSuiteTiming
{
    private static readonly TimeSpan LoadTolerantWait = TimeSpan.FromSeconds(15);

    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Initialize()
    {
        Bunit.BunitContext.DefaultWaitTimeout = LoadTolerantWait;
    }
}
