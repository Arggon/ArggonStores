using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Captures barcode scanner input (keyboard buffer with rapid keypress detection)
/// and fires events when a barcode is scanned. Physical barcode scanners send
/// keypresses that look like keyboard input — this service distinguishes them
/// from normal typing via timing, then calls the backend to look up the product.
///
/// Register as Scoped in Program.cs. Subscribe to BarcodeScanned in any page
/// or component that needs to react to scans.
///
/// For the POS page (Checkout.razor / PosLayout), a dedicated JS snippet in
/// PosLayout already handles barcode scanning and fills the product-search input.
/// That pattern is kept to avoid interfering with focus management there.
/// </summary>
public class BarcodeScanService : IBarcodeScanService
{
    private readonly IJSRuntime _js;
    private readonly IAuthState _authState;
    private readonly NavigationManager _navigation;
    private IJSObjectReference? _module;
    private bool _isListening;
    private bool _disposed;

    public event EventHandler<string>? BarcodeScanned;
    public event EventHandler? ScanSucceeded;

    public BarcodeScanService(IJSRuntime js, IAuthState authState, NavigationManager navigation)
    {
        _js = js;
        _authState = authState;
        _navigation = navigation;
    }

    public async Task StartListeningAsync(int keyGapMs = 50, int bufferTimeoutMs = 150, CancellationToken ct = default)
    {
        if (_isListening) return;

        try
        {
            _module = await _js.InvokeAsync<IJSObjectReference>("import", ct, "./js/barcode.js");
            await _module.InvokeVoidAsync("startListening", ct, DotNetObjectReference.Create(this), keyGapMs, bufferTimeoutMs);
            _isListening = true;
        }
        catch
        {
            // JS module not yet deployed — non-fatal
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
        catch
        {
            // Ignore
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
            catch { /* Ignore */ }
        }

        if (_module != null)
        {
            try { await _module.DisposeAsync(); } catch { /* Ignore */ }
        }
    }
}
