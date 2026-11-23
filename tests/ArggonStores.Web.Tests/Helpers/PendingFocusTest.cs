using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;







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
