using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using Microsoft.Extensions.Logging;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;












public class BarcodeScanService : IBarcodeScanService
{
    private readonly IJSRuntime _js;
    private readonly IAuthState _authState;
    private readonly NavigationManager _navigation;
    private readonly ILogger<BarcodeScanService> _logger;
    private IJSObjectReference? _module;
    private bool _isListening;
    private bool _disposed;

    public event EventHandler<string>? BarcodeScanned;
    public event EventHandler? ScanSucceeded;

    public BarcodeScanService(IJSRuntime js, IAuthState authState, NavigationManager navigation, ILogger<BarcodeScanService> logger)
    {
        _js = js;
        _authState = authState;
        _navigation = navigation;
        _logger = logger;
    }

    public async Task StartListeningAsync(int keyGapMs = 50, int bufferTimeoutMs = 150, int dupCooldownMs = 1500, CancellationToken ct = default)
    {
        if (_isListening) return;

        try
        {
            _module = await _js.InvokeAsync<IJSObjectReference>("import", ct, "./js/barcode.js");
            await _module.InvokeVoidAsync("startListening", ct, DotNetObjectReference.Create(this), keyGapMs, bufferTimeoutMs, dupCooldownMs);
            _isListening = true;
        }
        catch (Exception ex)
        {


            _logger.LogWarning(ex, "Failed to start barcode scanner listener");
        }
    }

    public async Task StopListeningAsync(CancellationToken ct = default)
    {
        if (!_isListening || _module == null) return;

        try
        {
            await _module.InvokeVoidAsync("stopListening", ct);
            _isListening = false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to stop barcode scanner listener");
        }
    }





    [JSInvokable]
    public void OnBarcodeScanned(string barcode)
    {
        if (string.IsNullOrWhiteSpace(barcode) || barcode.Length < 3) return;
        BarcodeScanned?.Invoke(this, barcode);
        ScanSucceeded?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        if (_isListening && _module != null)
        {
            try
            {
                await _module.InvokeVoidAsync("stopListening");
            }
            catch
            {


            }
        }

        if (_module != null)
        {


            try { await _module.DisposeAsync(); } catch { }
        }
    }
}
