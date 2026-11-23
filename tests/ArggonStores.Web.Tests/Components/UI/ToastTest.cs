using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ArggonStores.Web.Services;

namespace ArggonStores.Web.Tests.Components.UI;











public class ToastTest : BunitContext
{
    private readonly FakeTimeProvider _time = new();

    public ToastTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<TimeProvider>(_time);
    }

    private void Advance(int ms) => _time.Advance(TimeSpan.FromMilliseconds(ms));

    private IRenderedComponent<Toast> RenderToast(ToastType type)
    {
        return Render<Toast>(p =>
        {
            p.Add(x => x.Message, "Producto agregado al carrito.");
            p.Add(x => x.Type, type);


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








    [Fact]
    public void WarningToast_UsesSecondaryContainerTokenPair()
    {
        var cut = RenderToast(ToastType.Warning);

        var toast = cut.Find("div[role='alert']");
        Assert.Contains("bg-secondary-container", toast.GetAttribute("class"));
        Assert.Contains("text-on-secondary-container", toast.GetAttribute("class"));
    }





    [Fact]
    public void CloseButton_CarriesSpanishAccessibleName()
    {
        var cut = RenderToast(ToastType.Info);

        var close = cut.Find("button[aria-label='Cerrar']");
        Assert.Equal("Cerrar", close.GetAttribute("aria-label"));
        Assert.Contains("Cerrar", close.QuerySelector(".sr-only")!.TextContent);
    }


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
    public void LongToast_CloseButtonIsStickyAndTappable_AndTextBreaksWords()
    {
        var cut = RenderTimed(0, () => { });
        var toast = cut.Find(".toast-placement");
        Assert.Equal("true", toast.GetAttribute("aria-atomic"));
        Assert.False(string.IsNullOrEmpty(toast.GetAttribute("aria-live")));

        var close = cut.Find(".toast-placement > button[aria-label='Cerrar']");
        Assert.Contains("toast-close", close.ClassList);
        Assert.Contains("sticky", close.ClassList);
        Assert.Contains("top-0", close.ClassList);
        Assert.Contains("self-start", close.ClassList);
        Assert.Contains("shrink-0", close.ClassList);
        Assert.Contains("h-[44px]", close.ClassList);
        Assert.Contains("w-[44px]", close.ClassList);

        var text = cut.Find(".toast-placement > div");
        Assert.Contains("break-words", text.ClassList);
        Assert.Contains("min-w-0", text.ClassList);
        Assert.DoesNotContain("break-all", text.ClassList);
    }

    [Fact]
    public void MessageText_IsSpanishAndHyphenated()
    {
        var cut = RenderTimed(0, () => { });
        var text = cut.Find(".toast-placement > div");
        Assert.Equal("es", text.GetAttribute("lang"));
        Assert.Contains("hyphens-auto", text.ClassList);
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
        var cut = RenderTimed(Toast.DefaultDuration, () => closed = true);

        Advance(4999);
        Assert.Contains("animate-toast-in", cut.Find(".toast-placement").GetAttribute("class"));
        Advance(1);
        cut.WaitForAssertion(() => Assert.Contains("animate-toast-out", cut.Find(".toast-placement").GetAttribute("class")));
        Advance(300);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")));
        Assert.True(closed);
    }

    [Fact]
    public void ZeroDuration_NeverAutoDismisses()
    {
        var closed = false;
        var cut = RenderTimed(0, () => closed = true);

        Advance(60_000);
        Assert.False(closed);
        Assert.NotEmpty(cut.FindAll(".toast-placement"));
    }

    [Fact]
    public void Hover_PausesAutoDismiss_UntilMouseLeaves()
    {
        var closed = false;
        var cut = RenderTimed(5000, () => closed = true);

        Advance(2000);
        cut.Find(".toast-placement").MouseEnter();
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));
        Advance(60_000);
        Assert.False(closed);
        Assert.Contains("animate-toast-in", cut.Find(".toast-placement").GetAttribute("class"));

        cut.Find(".toast-placement").MouseLeave();
        Advance(2999);
        Assert.Contains("animate-toast-in", cut.Find(".toast-placement").GetAttribute("class"));
        Advance(1);
        cut.WaitForAssertion(() => Assert.Contains("animate-toast-out", cut.Find(".toast-placement").GetAttribute("class")));
        Advance(300);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")));
        Assert.True(closed);
    }

    [Fact]
    public void Focus_PausesAutoDismiss_UntilFocusLeaves()
    {
        var closed = false;
        var cut = RenderTimed(5000, () => closed = true);

        Advance(4800);
        cut.Find(".toast-placement").FocusIn();
        Advance(60_000);
        Assert.False(closed);

        cut.Find(".toast-placement").FocusOut();
        Advance(999);
        Assert.Contains("animate-toast-in", cut.Find(".toast-placement").GetAttribute("class"));
        Advance(1);
        cut.WaitForAssertion(() => Assert.Contains("animate-toast-out", cut.Find(".toast-placement").GetAttribute("class")));
        Advance(300);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")));
        Assert.True(closed);
    }

    [Fact]
    public void CloseButton_DismissesEvenWhilePaused()
    {
        var closed = false;
        var cut = RenderTimed(5000, () => closed = true);

        cut.Find(".toast-placement").MouseEnter();
        cut.Find("button[aria-label='Cerrar']").Click();
        Advance(300);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")));
        Assert.True(closed);
    }

    [Fact]
    public void ErrorToast_UsesReadableTextToken_AndLargeCloseTarget()
    {
        var cut = RenderToast(ToastType.Error);

        var cls = cut.Find(".toast-placement").GetAttribute("class");
        Assert.Contains("text-error", cls);
        Assert.DoesNotContain("text-on-error", cls);
        var close = cut.Find("button[aria-label='Cerrar']");
        Assert.Contains("h-[44px]", close.GetAttribute("class"));
        Assert.Contains("w-[44px]", close.GetAttribute("class"));
        Assert.Equal("0 0 20 20", close.QuerySelector("svg")!.GetAttribute("viewBox"));
    }

    [Fact]
    public void HoverAndFocus_RaisePausedChanged_ForServiceOwnedTimers()
    {
        var events = new List<bool>();
        var cut = Render<Toast>(p =>
        {
            p.Add(x => x.Message, "Producto agregado al carrito.");
            p.Add(x => x.Duration, 0);
            p.Add(x => x.OnPausedChanged, (bool paused) => events.Add(paused));
        });

        var toast = cut.Find(".toast-placement");
        toast.MouseEnter();
        cut.Find(".toast-placement").FocusIn();
        cut.Find(".toast-placement").MouseLeave();
        cut.Find(".toast-placement").FocusOut();

        Assert.Equal(new[] { true, false }, events);
    }

    [Fact]
    public void OnMount_RunsFocusAvoidance_SoAlreadyFocusedControlIsChecked()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");
        module.SetupModule("avoidFocused", _ => true);

        RenderToast(ToastType.Error);



        Assert.Single(module.Invocations["avoidFocused"]);
    }

    private IRenderedComponent<Toast> RenderStartPaused(Action onClose) => Render<Toast>(p =>
    {
        p.Add(x => x.Message, "Producto agregado al carrito.");
        p.Add(x => x.Duration, 5000);
        p.Add(x => x.StartPaused, true);
        p.Add(x => x.OnClose, onClose);
    });

    [Fact]
    public void StartPaused_StaysHeld_WhilePointerOrFocusIsOnTheNewToast()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");
        module.SetupModule("avoidFocused", _ => true);
        module.Setup<bool>("isHeldAfterEntrance", _ => true).SetResult(true);
        module.SetupVoid("dispose", _ => true).SetVoidResult();
        var closed = false;

        module.SetupModule("watchHold", _ => true);
        var cut = RenderStartPaused(() => closed = true);

        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));

        cut.Find(".toast-placement").MouseEnter();
        Advance(60_000);
        Assert.False(closed);

        cut.Find(".toast-placement").MouseLeave();
        Advance(5000);
        cut.WaitForAssertion(() => Assert.Contains("animate-toast-out", cut.Find(".toast-placement").GetAttribute("class")));
    }

    [Fact]
    public void StartPaused_ReleasesHold_WhenNewToastIsNotHovered()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");
        module.SetupModule("avoidFocused", _ => true);
        module.Setup<bool>("isHeldAfterEntrance", _ => true).SetResult(false);
        module.SetupVoid("dispose", _ => true).SetVoidResult();
        var events = new List<bool>();

        var cut = Render<Toast>(p =>
        {
            p.Add(x => x.Message, "Producto agregado al carrito.");
            p.Add(x => x.Duration, 0);
            p.Add(x => x.StartPaused, true);
            p.Add(x => x.OnPausedChanged, (bool paused) => events.Add(paused));
        });

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find(".toast-placement").GetAttribute("data-paused")));
        Assert.Equal(new[] { false }, events);
    }

    [Fact]
    public void StartPaused_UnconfirmedHold_AutoReleasesAfterFallback()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");
        module.SetupModule("avoidFocused", _ => true);
        module.Setup<bool>("isHeldAfterEntrance", _ => true).SetResult(true);
        module.SetupModule("watchHold", _ => true);
        module.SetupVoid("dispose", _ => true).SetVoidResult();
        var events = new List<bool>();
        var closed = false;

        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        Advance(Toast.StartPausedFallbackMs - 1);
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));
        Advance(1);

        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public async Task StartPaused_ReleasesHold_WhenWatchHoldReportsPointerLeft()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");
        module.SetupModule("avoidFocused", _ => true);
        module.Setup<bool>("isHeldAfterEntrance", _ => true).SetResult(true);
        module.SetupModule("watchHold", _ => true);
        module.SetupVoid("dispose", _ => true).SetVoidResult();
        var events = new List<bool>();
        var closed = false;

        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        await cut.InvokeAsync(() => cut.Instance.ReleaseStartHold());

        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public void StartPaused_FailsOpen_WhenAvoidFocusedThrows()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");


        _ = module;
        var events = new List<bool>();
        var closed = false;

        var cut = RenderStartPausedTimed(events.Add, () => closed = true);

        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    private BunitJSModuleInterop SetupUnconfirmedHoldModule(Func<bool> pointerOver)
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");
        module.SetupModule("avoidFocused", _ => true);
        module.Setup<bool>("isHeldAfterEntrance", _ => true).SetResult(true);
        module.SetupModule("watchHold", _ => true);
        module.SetupVoid("dispose", _ => true).SetVoidResult();
        module.SetupModule("watchLeave", _ => true);
        module.Setup<bool>("isPointerOver", _ => pointerOver()).SetResult(true);
        module.Setup<bool>("isPointerOver", _ => !pointerOver()).SetResult(false);
        return module;
    }

    [Fact]
    public void StartPaused_FocusThenBlur_ReleasesHold_WhenPointerNotOver()
    {

        var module = SetupUnconfirmedHoldModule(() => false);
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        cut.Find("button").FocusIn();
        Advance(Toast.StartPausedFallbackMs * 3);
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));

        cut.Find("button").FocusOut();
        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public void StartPaused_FocusThenBlur_KeepsHold_WhilePointerOver_AndReArmsFallback()
    {
        var over = true;
        var module = SetupUnconfirmedHoldModule(() => over);
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        cut.Find("button").FocusIn();
        cut.Find("button").FocusOut();
        cut.WaitForAssertion(() => Assert.Equal(2, module.Invocations["watchHold"].Count));
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));


        over = false;
        Advance(Toast.StartPausedFallbackMs);
        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public void StartPaused_Fallback_KeepsHold_WhilePointerReallyOver()
    {

        var over = true;
        var module = SetupUnconfirmedHoldModule(() => over);
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        Advance(Toast.StartPausedFallbackMs);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["isPointerOver"]));
        Advance(Toast.StartPausedFallbackMs - 1);
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));
        Assert.Empty(events);

        over = false;
        Advance(1);
        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public void StartPaused_FocusThenBlur_FailsOpen_WhenPointerCheckThrows()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");
        module.SetupModule("avoidFocused", _ => true);
        module.Setup<bool>("isHeldAfterEntrance", _ => true).SetResult(true);
        module.SetupModule("watchHold", _ => true);
        module.SetupVoid("dispose", _ => true).SetVoidResult();
        module.Setup<bool>("isPointerOver", _ => true).SetException(new JSException("isPointerOver failed"));
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        cut.Find("button").FocusIn();
        cut.Find("button").FocusOut();
        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public void StartPaused_ConfirmedHover_StillHolds_AfterFocusLeaves()
    {
        var module = SetupUnconfirmedHoldModule(() => false);
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        cut.Find(".toast-placement").MouseEnter();
        cut.Find("button").FocusIn();
        cut.Find("button").FocusOut();
        Advance(60_000);
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));
        Assert.Empty(module.Invocations["isPointerOver"]);

        cut.Find(".toast-placement").MouseLeave();
        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public async Task ConfirmedHover_WindowBlur_AlwaysReleasesAndResumes()
    {
        var module = SetupUnconfirmedHoldModule(() => true);
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchLeave"]));

        cut.Find(".toast-placement").MouseEnter();
        await cut.InvokeAsync(() => cut.Instance.PointerLeftWindow());
        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public async Task UnconfirmedHold_AfterBlur_FallbackAndFocusOut_NeverReHold()
    {

        var module = SetupUnconfirmedHoldModule(() => true);
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        cut.Find("button").FocusIn();
        await cut.InvokeAsync(() => cut.Instance.PointerLeftWindow());
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));
        cut.Find("button").FocusOut();
        AssertReleasedAndAutoDismisses(cut, events, () => closed);
        Assert.Empty(module.Invocations["isPointerOver"]);
        Assert.Single(module.Invocations["watchHold"]);
    }

    [Fact]
    public async Task AfterBlur_RealMouseEnter_HoldsAgain()
    {
        var module = SetupUnconfirmedHoldModule(() => true);
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchLeave"]));

        await cut.InvokeAsync(() => cut.Instance.PointerLeftWindow());
        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find(".toast-placement").GetAttribute("data-paused")));
        cut.Find(".toast-placement").MouseEnter();
        Advance(60_000);
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));
        Assert.False(closed);
    }

    [Fact]
    public async Task Dispose_CleansUpLeaveWatch()
    {

        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");
        module.SetupModule("avoidFocused", _ => true);
        module.SetupModule("watchLeave", _ => true);
        module.SetupVoid("dispose", _ => true).SetVoidResult();

        var cut = Render<Toast>(p =>
        {
            p.Add(x => x.Message, "Producto agregado al carrito.");
            p.Add(x => x.Duration, 0);
        });
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchLeave"]));
        Assert.Empty(module.Invocations["dispose"]);

        await cut.InvokeAsync(async () => await cut.Instance.DisposeAsync());


        cut.WaitForAssertion(() => Assert.Equal(2, module.Invocations["dispose"].Count));
    }

    private IRenderedComponent<Toast> RenderStartPausedTimed(Action<bool> onPaused, Action onClose) => Render<Toast>(p =>
    {
        p.Add(x => x.Message, "Producto agregado al carrito.");
        p.Add(x => x.Duration, 5000);
        p.Add(x => x.StartPaused, true);
        p.Add(x => x.OnPausedChanged, onPaused);
        p.Add(x => x.OnClose, onClose);
    });

    private void AssertReleasedAndAutoDismisses(IRenderedComponent<Toast> cut, List<bool> events, Func<bool> closed)
    {
        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find(".toast-placement").GetAttribute("data-paused")));
        Assert.Equal(new[] { false }, events);
        Advance(5000);
        cut.WaitForAssertion(() => Assert.Contains("animate-toast-out", cut.Find(".toast-placement").GetAttribute("class")));
        Advance(300);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")));
        Assert.True(SpinWait.SpinUntil(closed, TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void StartPaused_FailsOpen_WhenModuleImportThrows()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;

        var events = new List<bool>();
        var closed = false;

        var cut = RenderStartPausedTimed(events.Add, () => closed = true);

        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public void StartPaused_FailsOpen_WhenIsHeldThrows()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule("./js/toast.js");
        module.SetupModule("avoidFocused", _ => true);
        module.Setup<bool>("isHeldAfterEntrance", _ => true).SetException(new JSException("isHeldAfterEntrance failed"));
        module.SetupVoid("dispose", _ => true).SetVoidResult();
        var events = new List<bool>();
        var closed = false;

        var cut = RenderStartPausedTimed(events.Add, () => closed = true);

        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public void ServiceHost_Resumes_WhenToastJsThrows()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;

        var service = new ToastService(_time);
        Services.AddSingleton<IToastService>(service);
        service.Show("Primero", durationMs: 5000);
        service.PauseAutoDismiss();
        service.Show("Segundo", durationMs: 5000);

        Render<ArggonStores.Web.Components.Storefront.StorefrontToastHost>();

        Assert.False(service.IsAutoDismissPaused);
        _time.Advance(TimeSpan.FromMilliseconds(5000));
        Assert.Null(service.Current);
    }



    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HoverThenLeave_Dismisses_RegardlessOfEventArgsType(bool plainEventArgs)
    {
        var closed = false;
        var cut = RenderTimed(5000, () => closed = true);

        Advance(1000);
        if (plainEventArgs) cut.Find(".toast-placement").TriggerEvent("onmouseenter", EventArgs.Empty);
        else cut.Find(".toast-placement").MouseEnter();
        Advance(60_000);
        Assert.Contains("animate-toast-in", cut.Find(".toast-placement").GetAttribute("class"));

        if (plainEventArgs) cut.Find(".toast-placement").TriggerEvent("onmouseleave", EventArgs.Empty);
        else cut.Find(".toast-placement").MouseLeave();
        Assert.Equal("false", cut.Find(".toast-placement").GetAttribute("data-paused"));
        Advance(3999);
        Assert.Contains("animate-toast-in", cut.Find(".toast-placement").GetAttribute("class"));
        Advance(1);
        cut.WaitForAssertion(() => Assert.Contains("animate-toast-out", cut.Find(".toast-placement").GetAttribute("class")));
        Advance(300);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")));
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref closed), TimeSpan.FromSeconds(2)));
    }



    [Fact]
    public void Escape_ClosesToast_OtherKeysDoNot()
    {
        var closed = false;
        var cut = RenderTimed(60_000, () => closed = true);

        cut.Find(".toast-placement").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Contains("animate-toast-in", cut.Find(".toast-placement").GetAttribute("class"));

        cut.Find(".toast-placement").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(() => Assert.Contains("animate-toast-out", cut.Find(".toast-placement").GetAttribute("class")));
        Advance(300);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")));
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref closed), TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task CloseFromEscape_JsInvokable_ClosesToast()
    {
        var closed = false;
        var cut = RenderTimed(60_000, () => closed = true);

        await cut.InvokeAsync(() => cut.Instance.CloseFromEscape());
        Advance(300);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".toast-placement")));
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref closed), TimeSpan.FromSeconds(2)));
    }



    [Theory]
    [InlineData(ToastType.Error)]
    [InlineData(ToastType.Success)]
    public void CloseButton_IsFocusableLabelledAndPxSized(ToastType type)
    {
        var cut = RenderToast(type);

        var close = cut.Find("button.toast-close");
        Assert.Equal("button", close.GetAttribute("type"));
        Assert.Equal("Cerrar", close.GetAttribute("aria-label"));
        Assert.Equal("Escape", close.GetAttribute("aria-keyshortcuts"));
        Assert.Null(close.GetAttribute("tabindex"));
        Assert.Null(close.GetAttribute("disabled"));
        var cls = close.GetAttribute("class")!;
        Assert.Contains("h-[44px]", cls);
        Assert.Contains("w-[44px]", cls);
        Assert.DoesNotContain("h-11", cls);
    }

    [Fact]
    public void ErrorToast_StartsKeyboardWatch_AsUrgent()
    {
        var module = JSInterop.SetupModule("./js/toast.js");
        module.Mode = JSRuntimeMode.Loose;

        RenderToast(ToastType.Error);

        var call = module.Invocations.Single(i => i.Identifier == "watchKeys");
        Assert.Equal(true, call.Arguments[2]);
    }
}
