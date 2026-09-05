using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Services;

public class BarcodeScanServiceTest
{
    private readonly Mock<IJSRuntime> _jsRuntime;
    private readonly Mock<IAuthState> _authState;
    private readonly Mock<NavigationManager> _navigation;
    private readonly Mock<IJSObjectReference> _module;
    private readonly BarcodeScanService _service;

    public BarcodeScanServiceTest()
    {
        _jsRuntime = new Mock<IJSRuntime>();
        _authState = new Mock<IAuthState>();
        _navigation = new Mock<NavigationManager>();
        _module = new Mock<IJSObjectReference>();

        var defaultResult = new ValueTask<IJSVoidResult>();
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>(It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()))
            .Returns(defaultResult);

        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()))
            .ReturnsAsync(_module.Object);

        _service = new BarcodeScanService(_jsRuntime.Object, _authState.Object, _navigation.Object, NullLogger<BarcodeScanService>.Instance);
    }

    [Fact]
    public async Task StartListeningAsync_FirstCall_ImportsModuleAndStartsListening()
    {
        await _service.StartListeningAsync();

        _jsRuntime.Verify(
            r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()),
            Times.Once);
        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>("startListening", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()),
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
            m => m.InvokeAsync<IJSVoidResult>(It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()),
            Times.Never);
    }

    [Fact]
    public async Task StartListeningAsync_ImportFails_HandlesGracefully()
    {
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()))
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
            m => m.InvokeAsync<IJSVoidResult>("stopListening", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()),
            Times.Once);
    }

    [Fact]
    public async Task StopListeningAsync_WhenNotListening_DoesNothing()
    {
        await _service.StopListeningAsync();

        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>(It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()),
            Times.Never);
    }

    [Fact]
    public async Task StopListeningAsync_JsFails_HandlesGracefully()
    {
        await _service.StartListeningAsync();
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("stopListening", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()))
            .ThrowsAsync(new JSException("Stop failed"));

        var exception = await Record.ExceptionAsync(() => _service.StopListeningAsync());

        Assert.Null(exception);
    }

    [Fact]
    public void OnBarcodeScanned_ValidBarcode_FiresEvents()
    {
        var scannedEvents = new List<string>();
        var succeededCount = 0;
        _service.BarcodeScanned += (_, barcode) => scannedEvents.Add(barcode);
        _service.ScanSucceeded += (_, _) => succeededCount++;

        _service.OnBarcodeScanned("1234567890");

        Assert.Single(scannedEvents);
        Assert.Equal("1234567890", scannedEvents[0]);
        Assert.Equal(1, succeededCount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ab")]
    public void OnBarcodeScanned_InvalidBarcode_DoesNotFireEvents(string? barcode)
    {
        var scannedEvents = new List<string>();
        var succeededCount = 0;
        _service.BarcodeScanned += (_, b) => scannedEvents.Add(b);
        _service.ScanSucceeded += (_, _) => succeededCount++;

        _service.OnBarcodeScanned(barcode!);

        Assert.Empty(scannedEvents);
        Assert.Equal(0, succeededCount);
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
            m => m.InvokeAsync<IJSVoidResult>(It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()),
            Times.Never);
    }
}
