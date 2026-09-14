namespace ArggonStores.Web.Tests.Components.UI;

/// <summary>
/// ARIA role mapping of the UI <see cref="Toast"/> (OpenSpec change
/// update-toast-a11y-and-cleanup): the visible toast is the single live-channel
/// announcer, so success and informational toasts carry polite status semantics
/// (<c>role="status"</c>), while assertive <c>role="alert"</c> is reserved for
/// error toasts.
/// </summary>
public class ToastTest : BunitContext
{
    private IRenderedComponent<Toast> RenderToast(string type)
    {
        return Render<Toast>(p =>
        {
            p.Add(x => x.Message, "Producto agregado al carrito.");
            p.Add(x => x.Type, type);
            // Duration="0" leaves auto-dismiss to the centralized toast service
            // and keeps the component's own dismiss timer unarmed in tests.
            p.Add(x => x.Duration, 0);
        });
    }

    [Fact]
    public void ErrorToast_CarriesAssertiveAlertRole()
    {
        var cut = RenderToast("error");

        var toast = cut.Find("div[role='alert']");
        Assert.Contains("Producto agregado al carrito.", toast.TextContent);
        Assert.Empty(cut.FindAll("div[role='status']"));
    }

    [Fact]
    public void SuccessToast_CarriesPoliteStatusRole()
    {
        var cut = RenderToast("success");

        var toast = cut.Find("div[role='status']");
        Assert.Contains("Producto agregado al carrito.", toast.TextContent);
        Assert.Empty(cut.FindAll("div[role='alert']"));
    }

    [Fact]
    public void InfoToast_DefaultType_CarriesPoliteStatusRole()
    {
        var cut = RenderToast("info");

        var toast = cut.Find("div[role='status']");
        Assert.Contains("Producto agregado al carrito.", toast.TextContent);
        Assert.Empty(cut.FindAll("div[role='alert']"));
    }
}
