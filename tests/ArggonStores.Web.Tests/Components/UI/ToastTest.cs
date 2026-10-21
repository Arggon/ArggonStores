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
    public ToastTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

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

    // bug-toast-missing-token: the warning toast's text token is part of the
    // fix — `text-on-secondary-container` used to have no --color-
    // on-secondary-container definition, so the utility silently generated
    // nothing and the message inherited an arbitrary color. Pinning the class
    // usage here (the contrast math for the pair itself is pinned by
    // DesignTokenContrastTest) keeps the markup on the token pair that the
    // theme actually defines.
    [Fact]
    public void WarningToast_UsesSecondaryContainerTokenPair()
    {
        var cut = RenderToast(ToastType.Warning);

        var toast = cut.Find("div[role='alert']");
        Assert.Contains("bg-secondary-container", toast.GetAttribute("class"));
        Assert.Contains("text-on-secondary-container", toast.GetAttribute("class"));
    }

    // task-untranslated-aria-names: the dismiss control's accessible name is part
    // of the Spanish UI vocabulary ("Cerrar", like every other close button), so
    // screen readers never announce an English word mid-Spanish. The sr-only text
    // is pinned too — it is the visible-name fallback inside the button.
    [Fact]
    public void CloseButton_CarriesSpanishAccessibleName()
    {
        var cut = RenderToast(ToastType.Info);

        var close = cut.Find("button[aria-label='Cerrar']");
        Assert.Equal("Cerrar", close.GetAttribute("aria-label"));
        Assert.Contains("Cerrar", close.QuerySelector(".sr-only")!.TextContent);
    }

    // task-toast-responsive-placement: Designer spec.
    [Theory]
    [InlineData(ToastType.Success, "polite")]
    [InlineData(ToastType.Info, "polite")]
    [InlineData(ToastType.Error, "assertive")]
    [InlineData(ToastType.Warning, "assertive")]
    public void Toast_CarriesAriaLive(ToastType type, string expected)
    {
        var cut = RenderToast(type);

        Assert.Equal(expected, cut.Find(".toast-placement").GetAttribute("aria-live"));
    }

    [Fact]
    public void Toast_UsesResponsivePlacementClass_AndWrapsText()
    {
        var cut = RenderToast(ToastType.Info);

        var toast = cut.Find(".toast-placement");
        Assert.DoesNotContain("top-4", toast.GetAttribute("class"));
        Assert.Contains("break-words", toast.QuerySelector("div")!.GetAttribute("class"));
    }

    [Fact]
    public void DefaultDuration_IsFiveSeconds()
    {
        Assert.Equal(5000, new Toast().Duration);
    }

    private IRenderedComponent<Toast> RenderTimed(int duration, Action onClose)
    {
        return Render<Toast>(p =>
        {
            p.Add(x => x.Message, "Configuración guardada");
            p.Add(x => x.Type, ToastType.Success);
            p.Add(x => x.Duration, duration);
            p.Add(x => x.OnClose, onClose);
        });
    }

    [Fact]
    public void AutoDismiss_ClosesAfterDuration()
    {
        var closed = false;
        var cut = RenderTimed(150, () => closed = true);

        Assert.NotEmpty(cut.FindAll(".toast-placement"));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")), TimeSpan.FromSeconds(5));
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref closed), TimeSpan.FromSeconds(2)));
        Assert.Empty(cut.FindAll(".toast-placement"));
    }

    [Fact]
    public void ZeroDuration_NeverAutoDismisses()
    {
        var closed = false;
        var cut = RenderTimed(0, () => closed = true);

        Thread.Sleep(600);
        Assert.False(closed);
        Assert.NotEmpty(cut.FindAll(".toast-placement"));
    }

    [Fact]
    public void Hover_PausesAutoDismiss_UntilMouseLeaves()
    {
        var closed = false;
        var cut = RenderTimed(200, () => closed = true);

        cut.Find(".toast-placement").MouseEnter();
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));
        Thread.Sleep(700);
        Assert.False(closed);
        Assert.NotEmpty(cut.FindAll(".toast-placement"));

        cut.Find(".toast-placement").MouseLeave();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")), TimeSpan.FromSeconds(5));
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref closed), TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void Focus_PausesAutoDismiss_UntilFocusLeaves()
    {
        var closed = false;
        var cut = RenderTimed(200, () => closed = true);

        cut.Find(".toast-placement").FocusIn();
        Thread.Sleep(700);
        Assert.False(closed);

        cut.Find(".toast-placement").FocusOut();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")), TimeSpan.FromSeconds(5));
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref closed), TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void CloseButton_DismissesEvenWhilePaused()
    {
        var closed = false;
        var cut = RenderTimed(0, () => closed = true);

        cut.Find(".toast-placement").MouseEnter();
        cut.Find("button[aria-label='Cerrar']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")), TimeSpan.FromSeconds(5));
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref closed), TimeSpan.FromSeconds(2)));
    }
}
