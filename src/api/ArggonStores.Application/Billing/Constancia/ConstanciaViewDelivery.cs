using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Marks art. 10 ter constancias as Delivered via the Mi suscripción durable view (#1207).
/// Does not send email and does not touch <see cref="BillingOptions.ConstanciaEmailDeliveryEnabled"/>.
/// Idempotent: unique Delivered row per (constancia, store, MessageType=Constancia).
/// </summary>
public interface IConstanciaViewDelivery
{
    /// <summary>
    /// When <see cref="BillingOptions.ConstanciaViewEnabled"/> is on, append a Delivered
    /// delivery row with Channel=<c>Mi suscripción</c> so the 72h sweep clears.
    /// No-op when the flag is off or a Delivered Constancia row already exists.
    /// </summary>
    Task MarkAvailableAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default);
}

public sealed class ConstanciaViewDelivery : IConstanciaViewDelivery
{
    private readonly ISubscriptionConstanciaDeliveryRepository _deliveries;
    private readonly BillingOptions _billing;
    private readonly TimeProvider _time;
    private readonly ILogger<ConstanciaViewDelivery> _logger;

    public ConstanciaViewDelivery(
        ISubscriptionConstanciaDeliveryRepository deliveries,
        IOptions<BillingOptions> billing,
        TimeProvider time,
        ILogger<ConstanciaViewDelivery> logger)
    {
        _deliveries = deliveries;
        _billing = billing.Value;
        _time = time;
        _logger = logger;
    }

    public async Task MarkAvailableAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default)
    {
        if (!_billing.ConstanciaViewEnabled)
            return;

        if (await _deliveries.HasDeliveredAsync(
                constancia.Id,
                constancia.StoreId,
                SubscriptionConstanciaDelivery.MessageTypeConstancia,
                cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var now = _time.GetUtcNow().UtcDateTime;
        var row = SubscriptionConstanciaDelivery.Create(
            constancia.Id,
            constancia.StoreId,
            SubscriptionConstanciaDelivery.ChannelMiSuscripcion,
            SubscriptionConstanciaDelivery.OutcomeDelivered,
            now,
            SubscriptionConstanciaDelivery.MessageTypeConstancia);

        var inserted = await _deliveries.TryAddAsync(row, cancellationToken).ConfigureAwait(false);
        if (inserted)
        {
            _logger.LogInformation(
                "Constancia view delivery recorded store={StoreId} constanciaId={ConstanciaId} channel={Channel}",
                constancia.StoreId,
                constancia.Id,
                SubscriptionConstanciaDelivery.ChannelMiSuscripcion);
        }
    }
}

public sealed class NoOpConstanciaViewDelivery : IConstanciaViewDelivery
{
    public Task MarkAvailableAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
