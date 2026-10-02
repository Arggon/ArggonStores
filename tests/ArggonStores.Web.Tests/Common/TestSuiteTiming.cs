// bug-webtests-full-suite-flakes-under-load — class-level load tolerance for the
// whole assembly's bUnit waits.
//
// bUnit resolves the timeout of every WaitForAssertion/WaitForState/WaitForElement
// call through the static WaitForHelper.GetRuntimeTimeout, which falls back to
// BunitContext.DefaultWaitTimeout (1s out of the box). The flake family this item
// tracks failed exactly there: under full-suite parallel load the async chains the
// waits observe (mocked service calls dispatched through the renderer's
// single-work-item-at-a-time sync context, xUnit continuation scheduling, thread-pool
// queueing under CPU oversubscription) regularly take several seconds to settle —
// repro runs captured a 5s WaitUntil stall in Orders_HardLoad and 30s AwaitSeam
// stalls in the debounce tests, all passing in isolation.
//
// Raising the GLOBAL default makes every wait site load-tolerant without touching a
// single assertion: green runs still poll through in milliseconds (no runtime cost —
// only a genuinely broken behavior ever burns the bound), and per-call timeouts
// (GetRuntimeTimeout checks the explicit argument first) keep their meaning.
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
