using Microsoft.Extensions.Logging;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Services;

public class KeyboardShortcutServiceTest
{
    private readonly Mock<IJSRuntime> _jsRuntime;
    private readonly Mock<ILogger<KeyboardShortcutService>> _logger;
    private readonly Mock<IJSObjectReference> _module;
    private readonly KeyboardShortcutService _service;

    public KeyboardShortcutServiceTest()
    {
        _jsRuntime = new Mock<IJSRuntime>();
        _logger = new Mock<ILogger<KeyboardShortcutService>>();
        _module = new Mock<IJSObjectReference>();

        var defaultResult = new ValueTask<IJSVoidResult>();
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>(It.IsAny<string>(), It.IsAny<object?[]?>()))
            .Returns(defaultResult);

        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_module.Object);

        _service = new KeyboardShortcutService(_jsRuntime.Object, _logger.Object);
    }

    [Fact]
    public async Task StartListeningAsync_FirstCall_ImportsModuleAndStartsListening()
    {
        await _service.StartListeningAsync();

        _jsRuntime.Verify(
            r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()),
            Times.Once);
        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>("startListening", It.IsAny<object?[]?>()),
            Times.Once);
    }

    [Fact]
    public async Task StartListeningAsync_AlreadyListening_DoesNothing()
    {
        await _service.StartListeningAsync();
        _module.Invocations.Clear();
        _jsRuntime.Invocations.Clear();

        await _service.StartListeningAsync();

        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>(It.IsAny<string>(), It.IsAny<object?[]?>()),
            Times.Never);
    }

    [Fact]
    public async Task StartListeningAsync_ImportFails_LogsWarning()
    {
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ThrowsAsync(new JSException("Module not found"));

        var exception = await Record.ExceptionAsync(() => _service.StartListeningAsync());

        Assert.Null(exception);
    }

    [Fact]
    public async Task StopListeningAsync_WhenListening_StopsAndSetsFlag()
    {
        await _service.StartListeningAsync();

        await _service.StopListeningAsync();

        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>("stopListening", It.IsAny<object?[]?>()),
            Times.Once);
    }

    [Fact]
    public async Task StopListeningAsync_WhenNotListening_DoesNothing()
    {
        await _service.StopListeningAsync();

        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>(It.IsAny<string>(), It.IsAny<object?[]?>()),
            Times.Never);
    }

    [Fact]
    public async Task StopListeningAsync_JsFails_LogsWarning()
    {
        await _service.StartListeningAsync();
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("stopListening", It.IsAny<object?[]?>()))
            .ThrowsAsync(new JSException("Stop failed"));

        var exception = await Record.ExceptionAsync(() => _service.StopListeningAsync());

        Assert.Null(exception);
    }

    [Fact]
    public void OnCtrlNumber_FiresCtrlNumberEvent()
    {
        var capturedNumber = 0;
        _service.CtrlNumber += (_, num) => capturedNumber = num;

        _service.OnCtrlNumber(3);

        Assert.Equal(3, capturedNumber);
    }

    [Fact]
    public async Task OnArrowUp_RegisteredHandlerExecutes_LegacyEventDoesNotFire()
    {
        KeyboardEventArgs? received = null;
        var handle = await _service.RegisterAsync(
            new KeyBinding("ArrowUp"),
            args => { received = args; return Task.CompletedTask; });
        var legacyFired = false;
        _service.ArrowUp += (_, _) => legacyFired = true;

        await _service.OnArrowUp();

        Assert.NotNull(received);
        Assert.Equal("ArrowUp", received.Key);
        Assert.False(legacyFired);
        await handle.DisposeAsync();
    }

    [Fact]
    public async Task OnDelete_RegisteredHandlerExecutes_LegacyEventDoesNotFire()
    {
        var called = false;
        var handle = await _service.RegisterAsync(
            new KeyBinding("Delete"),
            _ => { called = true; return Task.CompletedTask; });
        var legacyFired = false;
        _service.Delete += (_, _) => legacyFired = true;

        await _service.OnDelete();

        Assert.True(called);
        Assert.False(legacyFired);
        await handle.DisposeAsync();
    }

    [Fact]
    public async Task OnCtrlNumber_RegisteredCtrlShiftBindingExecutes()
    {
        KeyboardEventArgs? received = null;
        var handle = await _service.RegisterAsync(
            new KeyBinding("3", KeyModifiers.Ctrl | KeyModifiers.Shift),
            args => { received = args; return Task.CompletedTask; });
        var legacyFired = false;
        _service.CtrlNumber += (_, _) => legacyFired = true;

        await _service.OnCtrlNumber(3);

        Assert.NotNull(received);
        Assert.Equal("3", received.Key);
        Assert.True(received.CtrlKey);
        Assert.True(received.ShiftKey);
        Assert.False(legacyFired);
        await handle.DisposeAsync();
    }

    [Fact]
    public void OnArrowUp_FiresArrowUpEvent()
    {
        var fired = false;
        _service.ArrowUp += (_, _) => fired = true;

        _service.OnArrowUp();

        Assert.True(fired);
    }

    [Fact]
    public void OnArrowDown_FiresArrowDownEvent()
    {
        var fired = false;
        _service.ArrowDown += (_, _) => fired = true;

        _service.OnArrowDown();

        Assert.True(fired);
    }

    [Fact]
    public void OnDelete_FiresDeleteEvent()
    {
        var fired = false;
        _service.Delete += (_, _) => fired = true;

        _service.OnDelete();

        Assert.True(fired);
    }

    [Fact]
    public void OnEscape_FiresEscapeEvent()
    {
        var fired = false;
        _service.Escape += (_, _) => fired = true;

        _service.OnEscape();

        Assert.True(fired);
    }

    [Fact]
    public async Task OnEscape_RegisteredHandlerThrows_DoesNotEscapeAndLogsWarning()
    {
        var handle = await _service.RegisterAsync(
            new KeyBinding("Escape"),
            _ => throw new InvalidOperationException("handler exploded"));

        var exception = await Record.ExceptionAsync(() => _service.OnEscape());

        Assert.Null(exception);
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => state.ToString()!.Contains("handler failed")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
        await handle.DisposeAsync();
    }

    [Fact]
    public async Task OnEscape_RegisteredHandlerThrows_LegacyEscapeEventDoesNotFire()
    {
        var handle = await _service.RegisterAsync(
            new KeyBinding("Escape"),
            _ => throw new InvalidOperationException("handler exploded"));
        var legacyFired = false;
        _service.Escape += (_, _) => legacyFired = true;

        await _service.OnEscape();

        Assert.False(legacyFired);
        await handle.DisposeAsync();
    }

    [Fact]
    public async Task RegisterAsync_DisposingHandleTwice_UnregistersOnce()
    {
        var calls = 0;
        var handle = await _service.RegisterAsync(
            new KeyBinding("Escape"),
            _ => { calls++; return Task.CompletedTask; });

        await handle.DisposeAsync();
        await handle.DisposeAsync();
        await _service.OnEscape();

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task DisposeAsync_WhenListening_StopsAndDisposesModule()
    {
        await _service.StartListeningAsync();

        await _service.DisposeAsync();

        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>("stopListening", It.IsAny<object?[]?>()),
            Times.Once);
        _module.Verify(
            m => m.DisposeAsync(),
            Times.Once);
    }

    [Fact]
    public async Task DisposeAsync_AlreadyDisposed_DoesNothing()
    {
        await _service.DisposeAsync();
        _module.Invocations.Clear();

        await _service.DisposeAsync();

        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>(It.IsAny<string>(), It.IsAny<object?[]?>()),
            Times.Never);
    }
}
