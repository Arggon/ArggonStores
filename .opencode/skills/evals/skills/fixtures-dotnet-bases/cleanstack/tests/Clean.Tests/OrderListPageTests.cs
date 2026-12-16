using Bunit;
using Bunit.TestDoubles;
using Xunit;

namespace Clean.Tests;

public class OrderListPageTests : TestContext
{
    [Fact]
    public void Render_RequiresNoLooseJsInterop()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var cut = RenderComponent<OrderListPage>();
        Assert.NotNull(cut);
    }
}
