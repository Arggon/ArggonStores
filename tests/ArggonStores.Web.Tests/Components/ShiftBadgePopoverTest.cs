using ArggonStores.Shared.CashShift;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace ArggonStores.Web.Tests.Components;








public class ShiftBadgePopoverTest : BunitContext
{
    private readonly Mock<IKeyboardShortcutService> _shortcuts = new();
    private readonly Mock<ICheckoutFacade> _checkoutFacade = new();
    private KeyBinding? _registeredBinding;
    private int _registeredPriority;
    private Func<KeyboardEventArgs, Task>? _registeredHandler;
    private Func<bool>? _canExecute;

    public ShiftBadgePopoverTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .Callback<KeyBinding, Func<KeyboardEventArgs, Task>, int, Func<bool>>(
                (binding, handler, priority, canExecute) =>
                {
                    _registeredBinding = binding;
                    _registeredHandler = handler;
                    _registeredPriority = priority;
                    _canExecute = canExecute;
                })
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        Services.AddSingleton(_shortcuts.Object);

        _checkoutFacade
            .Setup(f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(null, false, true, "no shift", false));
        Services.AddSingleton(_checkoutFacade.Object);

        Services.AddSingleton(new Mock<IShiftActionService>().Object);
        Services.AddSingleton(new Mock<ILogger<ShiftBadgePopover>>().Object);




        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.IsAuthenticated).Returns(true);
        Services.AddSingleton(authState.Object);
    }

    private IRenderedComponent<ShiftBadgePopover> RenderPopover()
        => Render<ShiftBadgePopover>();

    [Fact]
    public void Registers_EscapeHandler_AtPriority100()
    {
        RenderPopover();

        Assert.Equal("Escape", _registeredBinding!.Key);
        Assert.Equal(100, _registeredPriority);
    }





    [Fact]
    public void UnauthenticatedBoot_SkipsShiftProbe()
    {
        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.IsAuthenticated).Returns(false);
        Services.AddSingleton(authState.Object);

        RenderPopover();

        _checkoutFacade.Verify(
            f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }



    [Fact]
    public void AuthenticatedBoot_StillProbesCurrentShift_ExactlyOnce()
    {
        RenderPopover();

        _checkoutFacade.Verify(
            f => f.GetCurrentShiftAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void CanExecute_IsFalse_WhilePopoverClosed()
    {
        RenderPopover();

        Assert.NotNull(_canExecute);
        Assert.False(_canExecute!());
    }

    [Fact]
    public async Task Escape_ClosesOpenPopover()
    {
        var cut = RenderPopover();
        cut.Find("button").Click();
        Assert.Contains("No tenés un turno abierto", cut.Markup);
        Assert.True(_canExecute!());

        await cut.InvokeAsync(
            () => _registeredHandler!(new KeyboardEventArgs { Key = "Escape" }));

        Assert.DoesNotContain("No tenés un turno abierto", cut.Markup);
        Assert.False(_canExecute());
    }

    [Fact]
    public void AriaExpanded_RendersExplicitTrueFalse_Strings()
    {



        var cut = RenderPopover();
        var button = cut.Find("button");
        Assert.Equal("false", button.GetAttribute("aria-expanded"));

        button.Click();
        Assert.Equal("true", cut.Find("button").GetAttribute("aria-expanded"));
    }
}
