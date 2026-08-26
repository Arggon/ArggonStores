namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Service contract for barcode scanning. The concrete implementation also exposes
/// <c>OnBarcodeScanned</c> as a <c>[JSInvokable]</c> method for JS interop callbacks.
/// </summary>
public interface IBarcodeScanService : IAsyncDisposable
{
    /// <summary>Fires when a barcode has been fully scanned and decoded.</summary>
    event EventHandler<string>? BarcodeScanned;
    /// <summary>Fires when a scan sequence completes successfully.</summary>
    event EventHandler? ScanSucceeded;

    /// <summary>
    /// Starts listening for keyboard-based barcode scanner input.
    /// </summary>
    /// <param name="keyGapMs">Maximum milliseconds between keystrokes to consider them part of the same scan (default 50).</param>
    /// <param name="bufferTimeoutMs">Maximum milliseconds to wait for a complete scan before flushing the buffer (default 150).</param>
    /// <param name="dupCooldownMs">Cooldown in milliseconds during which an identical barcode is discarded (default 1500).</param>
    Task StartListeningAsync(int keyGapMs = 50, int bufferTimeoutMs = 150, int dupCooldownMs = 1500, CancellationToken ct = default);
    /// <summary>Stops listening for barcode scanner input and clears the buffer.</summary>
    Task StopListeningAsync(CancellationToken ct = default);
}
