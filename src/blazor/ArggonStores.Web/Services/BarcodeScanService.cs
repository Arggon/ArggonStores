using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using Microsoft.Extensions.Logging;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Captures barcode scanner input from HID scanners via the JS module in
/// js/barcode.js. The module listens to global keydown events and distinguishes
/// scanner bursts (rapid keystrokes terminated by Enter) from normal human
/// typing using timing heuristics; scans are captured even when focus is on an
/// input, textarea or contentEditable element.
///
/// Register as Scoped in Program.cs. Subscribe to <see cref="BarcodeScanned"/>
/// in any page or component that needs to react to scans;
/// <see cref="ScanSucceeded"/> fires after each successfully decoded scan.
/// </summary>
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
            // Non-fatal: scanning is an optional capability (module may be missing
            // or the browser may not support the required APIs).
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

    /// <summary>
    /// Called by the JS interop layer when a barcode is detected.
    /// Fires BarcodeScanned so pages can handle the scan.
    /// </summary>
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
                // Deliberate swallow: JS interop is unavailable after teardown; see ASP.NET Core
                // docs guidance on JSDisconnectedException during disposal.
            }
        }

        if (_module != null)
        {
            // Deliberate swallow: JS interop is unavailable after teardown; see ASP.NET Core
            // docs guidance on JSDisconnectedException during disposal.
            try { await _module.DisposeAsync(); } catch { }
        }
    }
}
