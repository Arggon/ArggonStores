using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;

/// <summary>
/// Unit tests for the pending-focus flag extracted at the 5th use of the
/// "flag + FocusAsync in OnAfterRenderAsync" idiom (task-issue-79). The load-bearing
/// contract is the reset-before-await semantics: a re-entry while the focus action
/// is in flight must not double-invoke it.
/// </summary>
public class PendingFocusTest
{
    [Fact]
    public async Task RunAsync_WithoutRequest_DoesNotInvokeFocus()
    {
        var pendingFocus = new PendingFocus();
        var invoked = false;

        await pendingFocus.RunAsync(() => { invoked = true; return Task.CompletedTask; });

        Assert.False(invoked);
    }

    [Fact]
    public async Task RunAsync_WithRequest_InvokesFocusOnce_AndConsumesTheRequest()
    {
        var pendingFocus = new PendingFocus();
        pendingFocus.Request();
        var invocations = 0;

        await pendingFocus.RunAsync(() => { invocations++; return Task.CompletedTask; });
        await pendingFocus.RunAsync(() => { invocations++; return Task.CompletedTask; });

        Assert.Equal(1, invocations);
    }

    [Fact]
    public async Task RunAsync_ResetsBeforeAwaitingFocus_ReentryDuringFocusDoesNotReinvoke()
    {
        var pendingFocus = new PendingFocus();
        pendingFocus.Request();
        var invocations = 0;

        await pendingFocus.RunAsync(() =>
        {
            invocations++;
            // A re-render while the focus interop is in flight re-enters
            // OnAfterRenderAsync; pending is already reset, so no second focus.
            return pendingFocus.RunAsync(() => { invocations++; return Task.CompletedTask; });
        });

        Assert.Equal(1, invocations);
    }

    [Fact]
    public async Task Requested_FocusesOnFirstRunWithoutAnExplicitRequest()
    {
        var pendingFocus = PendingFocus.Requested();
        var invocations = 0;

        await pendingFocus.RunAsync(() => { invocations++; return Task.CompletedTask; });

        Assert.Equal(1, invocations);
    }

    [Fact]
    public async Task Request_WhileAlreadyPending_StaysSingleFocus()
    {
        var pendingFocus = new PendingFocus();
        pendingFocus.Request();
        pendingFocus.Request();
        var invocations = 0;

        await pendingFocus.RunAsync(() => { invocations++; return Task.CompletedTask; });

        Assert.Equal(1, invocations);
    }
}
