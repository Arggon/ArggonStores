using ArggonStores.Application.Orders;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Api.Services;

/// <summary>
/// Releases stale storefront stock reservations (task-storefront-stock-reservation):
/// pending orders that still hold reserved stock after their TTL are cancelled through
/// IOrderService, which restores the stock. Card orders expire after CardTtl (the
/// customer abandoned the MercadoPago checkout); cash pickup orders after CashTtl
/// (the customer never came to pay at the counter).
/// </summary>
public class OrderReservationExpiryService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OrderReservationExpiryService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeSpan _cardTtl;
    private readonly TimeSpan _cashTtl;
    private readonly TimeProvider _timeProvider;

    public OrderReservationExpiryService(
        IServiceScopeFactory scopeFactory,
        ILogger<OrderReservationExpiryService> logger,
        TimeSpan cardTtl,
        TimeSpan cashTtl,
        TimeSpan? initialDelay = null,
        TimeSpan? period = null,
        TimeProvider? timeProvider = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _cardTtl = cardTtl;
        _cashTtl = cashTtl;
        _initialDelay = initialDelay ?? TimeSpan.FromMinutes(1);
        _period = period ?? TimeSpan.FromMinutes(5);
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(_initialDelay, _timeProvider, stoppingToken);

            using var timer = new PeriodicTimer(_period, _timeProvider);

            do
            {
                await SweepAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            _logger.LogDebug(ex, "Order reservation expiry service stopped");
        }
    }

    internal async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            // Platform only for the cross-store listing; ExpireStaleReservationsAsync
            // then RunAs each order's store for cancel/stock restore (#1006 S2).
            using (scope.ServiceProvider.GetRequiredService<ITenantContext>()
                .RunAsPlatform("order-reservation-expiry-sweep"))
            {
                var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
                var cancelled = await orders.ExpireStaleReservationsAsync(_cardTtl, _cashTtl, cancellationToken: stoppingToken);

                if (cancelled > 0)
                {
                    _logger.LogInformation("Cancelled {Count} pending orders with expired stock reservations", cancelled);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Failed to expire stale order stock reservations");
        }
    }
}
