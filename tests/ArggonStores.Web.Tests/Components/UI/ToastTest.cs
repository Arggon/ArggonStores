using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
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

    // #825: a long toast at 200% text grew taller than the viewport. The container
    // scrolls inside itself (CSS on .toast-placement); the close button stays pinned,
    // keeps a 44px target, and the text breaks only between letters as a last resort.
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
        Advance(2999); // resumes with the remaining 3 s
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
        Advance(999); // remaining 200 ms is floored to 1 s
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
        cut.Find(".toast-placement").MouseLeave(); // still focused: stays paused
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

        // The JS check runs on mount (catching focus that was already on a control),
        // again on the next frame, on animationend and on scroll; see js/toast.js.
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
        // A real hover confirms the hold, so the 10 s fallback no longer applies.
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
        // Strict mode with avoidFocused unplanned: the module call throws
        // (bUnit cannot plan an exception for an IJSObjectReference-returning call).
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
        // QA on #713 at 52162c02: pointer on a replacement toast, focus Cerrar, move focus away.
        var module = SetupUnconfirmedHoldModule(() => false);
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        cut.Find("button").FocusIn();
        Advance(Toast.StartPausedFallbackMs * 3); // focus holds; fallback is suspended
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

        // Pointer left without any event reaching us: the re-armed fallback releases.
        over = false;
        Advance(Toast.StartPausedFallbackMs);
        AssertReleasedAndAutoDismisses(cut, events, () => closed);
    }

    [Fact]
    public void StartPaused_Fallback_KeepsHold_WhilePointerReallyOver()
    {
        // Designer P3 on #713: Firefox/Safari may not fire mouseenter for a toast under the pointer.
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
        // QA on #713 at 2811e0ab: after blur/leave the re-check trusted a stale :hover/hit-test.
        var module = SetupUnconfirmedHoldModule(() => true);
        var events = new List<bool>();
        var closed = false;
        var cut = RenderStartPausedTimed(events.Add, () => closed = true);
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["watchHold"]));

        cut.Find("button").FocusIn();                 // focus holds by itself
        await cut.InvokeAsync(() => cut.Instance.PointerLeftWindow());
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));
        cut.Find("button").FocusOut();               // pointer re-check says "over", must be ignored
        AssertReleasedAndAutoDismisses(cut, events, () => closed);
        Assert.Empty(module.Invocations["isPointerOver"]);   // no stale re-check
        Assert.Single(module.Invocations["watchHold"]);      // no re-armed watch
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
        Advance(60_000);                              // holds indefinitely while really hovered
        Assert.Equal("true", cut.Find(".toast-placement").GetAttribute("data-paused"));
        Assert.False(closed);
    }

    [Fact]
    public async Task Dispose_CleansUpLeaveWatch()
    {
        // Reviewer nit on #713 round 5: the lifetime blur/leave watcher is detached on dispose.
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

        // One dispose for the placement handle, one for the leave watch.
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
        // Strict mode with no module planned: the import throws.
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
        // Strict mode with no module planned: the import throws.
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

    // QA on #713: in the browser mouseenter/mouseleave may arrive as plain
    // EventArgs; hover then leave must still resume and dismiss.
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

    // #874: Esc closes the toast (focused inside it; the document-level toast.js
    // watch calls CloseFromEscape when focus is elsewhere).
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

    // #874: the close button is a real, labelled, focusable button that names its
    // Esc shortcut, and is sized in px (44x44) so 200% text doesn't double it.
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
