using ArggonStores.Web.Services;

namespace ArggonStores.Web.Tests.Components.UI;

/// <summary>
/// ARIA role mapping of the UI <see cref="Toast"/> (OpenSpec change
/// update-toast-a11y-and-cleanup, typed parameter per task-issue-14): the
/// visible toast is the single live-channel announcer, so success and
/// informational toasts carry polite status semantics (<c>role="status"</c>),
/// while assertive <c>role="alert"</c> is reserved for error and warning
/// toasts. The <c>Type</c> parameter is the <see cref="ToastType"/> enum, so an
/// unknown or misspelled severity no longer compiles into a silent
/// degradation to <c>role="status"</c>.
/// </summary>
public class ToastTest : BunitContext
{
    private IRenderedComponent<Toast> RenderToast(ToastType type)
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
        var cut = RenderToast(ToastType.Error);

        var toast = cut.Find("div[role='alert']");
        Assert.Contains("Producto agregado al carrito.", toast.TextContent);
        Assert.Empty(cut.FindAll("div[role='status']"));
    }

    [Fact]
    public void WarningToast_CarriesAssertiveAlertRole()
    {
        var cut = RenderToast(ToastType.Warning);

        var toast = cut.Find("div[role='alert']");
        Assert.Contains("Producto agregado al carrito.", toast.TextContent);
        Assert.Empty(cut.FindAll("div[role='status']"));
    }

    [Fact]
    public void SuccessToast_CarriesPoliteStatusRole()
    {
        var cut = RenderToast(ToastType.Success);

        var toast = cut.Find("div[role='status']");
        Assert.Contains("Producto agregado al carrito.", toast.TextContent);
        Assert.Empty(cut.FindAll("div[role='alert']"));
    }

    [Fact]
    public void InfoToast_DefaultType_CarriesPoliteStatusRole()
    {
        var cut = RenderToast(ToastType.Info);

        var toast = cut.Find("div[role='status']");
        Assert.Contains("Producto agregado al carrito.", toast.TextContent);
        Assert.Empty(cut.FindAll("div[role='alert']"));
    }
}
