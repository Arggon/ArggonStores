using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Constancia;

public class ConstanciaViewDeliveryTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid SubId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid CancelId = Guid.Parse("99999999-8888-7777-6666-555555555555");

    private static SubscriptionConstancia Sample()
    {
        var now = DateTime.Parse("2026-11-05T12:00:00Z").ToUniversalTime();
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        var body = renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = "BAJA-TEST",
            StoreName = "Tienda",
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
            RequestedAtUtc = now,

            IssuedAtUtc = now,
            DecidedAtUtc = now,
        });
        return SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-TEST",
            now, body, renderer.TemplateKey, now);
    }

    [Fact]
    public async Task MarkAvailable_FlagOff_DoesNotInsert()
    {
        var deliveries = new Mock<ISubscriptionConstanciaDeliveryRepository>(MockBehavior.Strict);
        var sut = new ConstanciaViewDelivery(
            deliveries.Object,
            Options.Create(new BillingOptions { ConstanciaViewEnabled = false }),
            TimeProvider.System,
            NullLogger<ConstanciaViewDelivery>.Instance);

        await sut.MarkAvailableAsync(Sample());
        deliveries.Verify(
            d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task MarkAvailable_FlagOn_InsertsMiSuscripcionDelivered()
    {
        var constancia = Sample();
        SubscriptionConstanciaDelivery? saved = null;
        var deliveries = new Mock<ISubscriptionConstanciaDeliveryRepository>(MockBehavior.Strict);
        deliveries
            .Setup(d => d.HasDeliveredAsync(
                constancia.Id, constancia.StoreId,
                SubscriptionConstanciaDelivery.MessageTypeConstancia,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries
            .Setup(d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstanciaDelivery, CancellationToken>((row, _) => saved = row)
            .ReturnsAsync(true);

        var now = DateTime.Parse("2026-11-05T15:00:00Z").ToUniversalTime();
        var sut = new ConstanciaViewDelivery(
            deliveries.Object,
            Options.Create(new BillingOptions { ConstanciaViewEnabled = true }),
            new FixedTime(now),
            NullLogger<ConstanciaViewDelivery>.Instance);

        await sut.MarkAvailableAsync(constancia);

        Assert.NotNull(saved);
        Assert.Equal(SubscriptionConstanciaDelivery.ChannelMiSuscripcion, saved!.Channel);
        Assert.Equal(SubscriptionConstanciaDelivery.OutcomeDelivered, saved.Outcome);
        Assert.Equal(SubscriptionConstanciaDelivery.MessageTypeConstancia, saved.MessageType);
        Assert.Equal(constancia.Id, saved.ConstanciaId);
        Assert.Equal(constancia.StoreId, saved.StoreId);
        Assert.Null(saved.EmailSendRecordId);
        Assert.Equal(now, saved.OccurredAt);
    }

    [Fact]
    public async Task MarkAvailable_AlreadyDelivered_SkipsInsert()
    {
        var constancia = Sample();
        var deliveries = new Mock<ISubscriptionConstanciaDeliveryRepository>(MockBehavior.Strict);
        deliveries
            .Setup(d => d.HasDeliveredAsync(
                constancia.Id, constancia.StoreId,
                SubscriptionConstanciaDelivery.MessageTypeConstancia,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var sut = new ConstanciaViewDelivery(
            deliveries.Object,
            Options.Create(new BillingOptions { ConstanciaViewEnabled = true }),
            TimeProvider.System,
            NullLogger<ConstanciaViewDelivery>.Instance);

        await sut.MarkAvailableAsync(constancia);
        deliveries.Verify(
            d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private sealed class FixedTime : TimeProvider
    {
        private readonly DateTimeOffset _now;
        public FixedTime(DateTime utc) => _now = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
        public override DateTimeOffset GetUtcNow() => _now;
    }
}
