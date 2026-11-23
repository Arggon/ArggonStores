namespace ArggonStores.Web.Services.Abstractions;





public interface IBarcodeScanService : IAsyncDisposable
{

    event EventHandler<string>? BarcodeScanned;

    event EventHandler? ScanSucceeded;







    Task StartListeningAsync(int keyGapMs = 50, int bufferTimeoutMs = 150, int dupCooldownMs = 1500, CancellationToken ct = default);

    Task StopListeningAsync(CancellationToken ct = default);
}
