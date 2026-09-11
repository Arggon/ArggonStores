using System.Reflection;

namespace ArggonStores.Web.Tests;

// Invariant: ANY test that reaches the static LocalStorage JS-module cache — directly,
// via AuthState, or via a cart state service (StorefrontCartState / PosCartState) —
// MUST join this collection. DisableParallelization guarantees these tests never run
// concurrently with ANY other test (a plain named collection would only serialize its
// own members against each other). When adding a new consumer, annotate the test class
// with [Collection(nameof(LocalStorageCollection))].
[CollectionDefinition("LocalStorage", DisableParallelization = true)]
public class LocalStorageCollection
{
}

// Shared per-test reset for the static LocalStorage cache. Reflection-based on purpose:
// production LocalStorage keeps a static module cache + init semaphore until the planned
// instance-based refactor, and tests must not change production code for test seams.
public static class LocalStorageTestReset
{
    // Clears LocalStorage._module so a disposed JS-module mock from a previous test can
    // never leak into the next one. Called from each member test class constructor, which
    // xUnit runs once per test — a true per-test reset.
    //
    // Only _module is reset; _initLock is left alone: it can never be left in a bad
    // state — LocalStorage.GetModuleAsync releases it in a finally, so a stale lock
    // cannot survive a test. The reset is safe with respect to
    // concurrency ONLY because:
    // 1) the LocalStorage collection is serialized (DisableParallelization above), so no
    //    other test touches the cache while this runs, and
    // 2) the reset happens in the constructor, before the test body (and any code that
    //    would enter GetModuleAsync concurrently) starts.
    public static void Reset()
    {
        var field = typeof(LocalStorage).GetField("_module",
            BindingFlags.Static | BindingFlags.NonPublic);
        // Fail loudly if the private field is renamed — a silent no-op here would
        // quietly reintroduce the disposed-mock leak this reset exists to prevent.
        Assert.NotNull(field);
        field.SetValue(null, null);
    }
}

// Bounded condition-polling wait, the service-test analogue of bUnit's
// WaitForState/WaitForAssertion (which require a rendered component tree). Never
// asserts immediately after an awaited async operation: it loops on the condition
// with a hard timeout, so the assertion path is deterministic — no fixed sleeps.
public static class TestWait
{
    public static async Task UntilAsync(Func<bool> condition, int timeoutMilliseconds = 1000, int pollMilliseconds = 10)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException("Condition was not met within the timeout period.");
            await Task.Delay(pollMilliseconds);
        }
    }
}
