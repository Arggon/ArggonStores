using ArggonStores.Application.MercadoPago;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Api.Services;

/// <summary>
/// Background hosted service that rotates per-store MercadoPago OAuth tokens
/// before they expire (design D2, task 7.4). Access tokens live ~180 days and
/// the refresh token is rotated on every refresh, so the service refreshes each
/// OAuth-configured store whose last successful rotation (<c>MercadoPagoUpdatedAt</c>)
/// is older than the configured threshold. Each store is refreshed single-flight
/// (the service acquires a row lock on the store settings row).
/// </summary>
public class MercadoPagoOAuthTokenRefreshService : BackgroundService
{
    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromHours(1);
    private const int DefaultRefreshBeforeDays = 150;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MercadoPagoOAuthTokenRefreshService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly int _refreshBeforeDays;

    public MercadoPagoOAuthTokenRefreshService(
        IServiceScopeFactory scopeFactory,
        ILogger<MercadoPagoOAuthTokenRefreshService> logger,
        TimeSpan? initialDelay = null,
        TimeSpan? period = null,
        int? refreshBeforeDays = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _initialDelay = initialDelay ?? DefaultInitialDelay;
        _period = period ?? DefaultPeriod;
        _refreshBeforeDays = refreshBeforeDays ?? DefaultRefreshBeforeDays;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation(
                "MercadoPago OAuth token refresh service started (period: {Period}, refresh before: {RefreshBeforeDays} days).",
                _period, _refreshBeforeDays);

            await Task.Delay(_initialDelay, stoppingToken);

            using var timer = new PeriodicTimer(_period);

            do
            {
                await RefreshDueStoresAsync(stoppingToken);
                await PurgeExpiredOAuthStatesAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            _logger.LogDebug(ex, "MercadoPago OAuth token refresh service stopped");
        }
    }

    private async Task RefreshDueStoresAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Architect M1 / ADR-0008: platform sweep lists store ids, then each store gets
            // its own DI scope (new PosDbContext + ITenantContext + RunAs).
            List<Guid> dueStores;
            using (var sweepScope = _scopeFactory.CreateScope())
            {
                var tenant = sweepScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAsPlatform("mercadopago-oauth-token-refresh-sweep"))
                {
                    var dbContext = sweepScope.ServiceProvider.GetRequiredService<PosDbContext>();
                    var rotationCutoff = DateTime.UtcNow.AddDays(-_refreshBeforeDays);

                    dueStores = await dbContext.StoreSettings
                        .AsNoTracking()
                        .Where(s => s.MercadoPagoEnabled == true
                            && s.MercadoPagoRefreshTokenEncrypted != null
                            && (s.MercadoPagoUpdatedAt == null || s.MercadoPagoUpdatedAt < rotationCutoff))
                        .Select(s => s.StoreId)
                        .ToListAsync(stoppingToken);
                }
            }

            if (dueStores.Count == 0)
            {
                return;
            }

            _logger.LogInformation("Found {Count} MercadoPago OAuth stores due for token rotation", dueStores.Count);

            foreach (var storeId in dueStores)
            {
                stoppingToken.ThrowIfCancellationRequested();
                using var storeScope = _scopeFactory.CreateScope();
                var tenant = storeScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAs(storeId, "mercadopago-oauth-token-refresh-store"))
                {
                    var oauthService = storeScope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthService>();
                    await RefreshStoreAsync(oauthService, storeId, stoppingToken);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Failed to refresh MercadoPago OAuth tokens");
        }
    }

    /// <summary>
    /// Sweeps expired or consumed OAuth link states (Security #724, P3-2) so the table stays
    /// small even when nobody starts a new flow.
    /// </summary>
    private async Task PurgeExpiredOAuthStatesAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>()
                .RunAsPlatform("mercadopago-oauth-state-purge"))
            {
                var stateStore = scope.ServiceProvider.GetRequiredService<IMercadoPagoOAuthStateStore>();
                var purged = await stateStore.PurgeExpiredAsync(stoppingToken);
                if (purged > 0)
                {
                    _logger.LogInformation("Purged {Count} expired MercadoPago OAuth link states", purged);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Failed to purge expired MercadoPago OAuth link states");
        }
    }

    private async Task RefreshStoreAsync(
        IMercadoPagoOAuthService oauthService,
        Guid storeId,
        CancellationToken stoppingToken)
    {
        var result = await oauthService.RefreshStoreCredentialsAsync(storeId, stoppingToken);

        if (result.Refreshed)
        {
            _logger.LogInformation("Refreshed MercadoPago OAuth credentials for store {StoreId}", storeId);
            return;
        }

        if (result.RequiresReAuthorization)
        {
            _logger.LogWarning(
                "MercadoPago OAuth refresh failed for store {StoreId} — the seller account must be re-authorized. Error: {Error}",
                storeId, result.Error);
            return;
        }

        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            _logger.LogError(
                "MercadoPago OAuth refresh failed for store {StoreId}. Error: {Error}",
                storeId, result.Error);
        }
    }
}
