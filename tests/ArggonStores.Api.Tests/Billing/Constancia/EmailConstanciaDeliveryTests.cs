using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Application.Email;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Constancia;

public class EmailConstanciaDeliveryTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid SubId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid CancelId = Guid.Parse("99999999-8888-7777-6666-555555555555");
    private static readonly DateTime Now = DateTime.Parse("2026-11-04T12:00:00Z").ToUniversalTime();

    private static SubscriptionConstancia NewConstancia(
        string kind = SubscriptionCancelReasons.Baja,
        string tramite = "BAJA-ACUSE-1")
    {
        var requested = Now.AddHours(-1);
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        var body = renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = tramite,
            StoreId = StoreId,
            StoreName = "Tienda",
            Kind = kind,
            RequestedAtUtc = requested,
            DecidedAtUtc = requested,
        });
        return SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, kind, tramite, requested, body, renderer.TemplateKey, requested);
    }

    private static Store CreateStoreWithEmail(string email) =>
        new(
            id: StoreId,
            name: "Tienda",
            address: "Calle Falsa 123",
            phone: null,
            email: email,
            hours: null,
            logoUrl: null,
            latitude: null,
            longitude: null,
            subdomain: "tienda-test",
            createdAt: Now);

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _now;
        public FixedTimeProvider(DateTime utc) => _now = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private static EmailConstanciaDelivery CreateSut(
        out Mock<IEmailSender> email,
        out Mock<IEmailSendRecordRepository> sends,
        out Mock<ISubscriptionConstanciaDeliveryRepository> deliveries,
        out Mock<IUnitOfWork> uow,
        out Mock<IStoreRepository> stores,
        bool flagEnabled = true,
        IConstanciaTemplateRenderer? renderer = null)
    {
        email = new Mock<IEmailSender>(MockBehavior.Strict);
        sends = new Mock<IEmailSendRecordRepository>(MockBehavior.Strict);
        deliveries = new Mock<ISubscriptionConstanciaDeliveryRepository>(MockBehavior.Strict);
        uow = new Mock<IUnitOfWork>(MockBehavior.Loose);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        stores = new Mock<IStoreRepository>(MockBehavior.Strict);

        var billing = Options.Create(new BillingOptions { ConstanciaEmailDeliveryEnabled = flagEnabled });
        return new EmailConstanciaDelivery(
            billing,
            email.Object,
            renderer ?? new LegalConstanciaTemplateRenderer(),
            stores.Object,
            sends.Object,
            deliveries.Object,
            uow.Object,
            new FixedTimeProvider(Now),
            NullLogger<EmailConstanciaDelivery>.Instance);
    }

    [Fact]
    public async Task DeliverAsync_FlagOff_IsNoOp()
    {
        var sut = CreateSut(out var email, out _, out _, out _, out _, flagEnabled: false);
        await sut.DeliverAsync(NewConstancia());
        email.Verify(
            e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task DeliverAsync_Success_InsertsDeliveredRow_AndRecordsMaskedSend()
    {
        var row = NewConstancia();
        var sut = CreateSut(out var email, out var sends, out var deliveries, out var uow, out var stores);
        var store = CreateStoreWithEmail("merchant@tienda.example");
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(store);

        EmailSendRecord? added = null;
        SubscriptionConstanciaDelivery? delivery = null;
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()))
            .Callback<EmailSendRecord, CancellationToken>((r, _) => added = r)
            .Returns(Task.CompletedTask);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.AddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstanciaDelivery, CancellationToken>((r, _) => delivery = r)
            .Returns(Task.CompletedTask);

        email.Setup(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EmailSendResult.Ok("op-1"));

        await sut.DeliverAsync(row);

        // Constancia row stays create-time pending (append-only).
        Assert.Equal(SubscriptionConstancia.DeliveryStatusPending, row.DeliveryStatus);
        Assert.Equal(SubscriptionConstancia.ChannelPending, row.Channel);
        Assert.NotNull(added);
        Assert.Equal(EmailSendRecord.StatusSucceeded, added!.Status);
        Assert.Equal(EmailAddressMasking.Mask("merchant@tienda.example"), added.MaskedTo);
        Assert.Equal(EmailConstanciaDelivery.IdempotencyKeyFor(row.TramiteId, row.Kind), added.IdempotencyKey);
        Assert.DoesNotContain("merchant@", added.MaskedTo, StringComparison.Ordinal);
        Assert.NotNull(delivery);
        Assert.Equal(SubscriptionConstanciaDelivery.OutcomeDelivered, delivery!.Outcome);
        Assert.Equal(row.Id, delivery.ConstanciaId);
        Assert.Equal(added.Id, delivery.EmailSendRecordId);
        email.Verify(e => e.SendAsync(
            It.Is<EmailMessage>(m =>
                m.IdempotencyKey == added.IdempotencyKey
                && m.StoreId == StoreId
                && m.MessageType == EmailConstanciaDelivery.MessageType),
            It.IsAny<CancellationToken>()), Times.Once);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task DeliverAsync_Ambiguous_InsertsUnknown_AndDoesNotResendOnSecondCall()
    {
        var row = NewConstancia(tramite: "BAJA-AMB-1");
        var sut = CreateSut(out var email, out var sends, out var deliveries, out _, out var stores);
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateStoreWithEmail("merchant@tienda.example"));

        EmailSendRecord? existing = null;
        SubscriptionConstanciaDelivery? delivery = null;
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => existing);
        sends.Setup(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()))
            .Callback<EmailSendRecord, CancellationToken>((r, _) => existing = r)
            .Returns(Task.CompletedTask);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => delivery);
        deliveries.Setup(d => d.AddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstanciaDelivery, CancellationToken>((r, _) => delivery = r)
            .Returns(Task.CompletedTask);

        email.Setup(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EmailSendResult.Unknown("op-x", "ambiguous"));

        await sut.DeliverAsync(row);
        Assert.Equal(SubscriptionConstanciaDelivery.OutcomeUnknown, delivery!.Outcome);
        Assert.Equal(SubscriptionConstancia.DeliveryStatusPending, row.DeliveryStatus);

        await sut.DeliverAsync(row);
        email.Verify(
            e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeliverAsync_PriorSucceeded_InsertsDeliveredWithoutResend()
    {
        var row = NewConstancia(tramite: "BAJA-IDEMP-1");
        var key = EmailConstanciaDelivery.IdempotencyKeyFor(row.TramiteId, row.Kind);
        var prior = EmailSendRecord.Create(
            StoreId, key, EmailConstanciaDelivery.MessageType,
            EmailAddressMasking.Mask("merchant@tienda.example"),
            EmailSendRecord.StatusSucceeded, Now, "op-prior");

        var sut = CreateSut(out var email, out var sends, out var deliveries, out _, out var stores);
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateStoreWithEmail("merchant@tienda.example"));
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstanciaDelivery?)null);
        SubscriptionConstanciaDelivery? delivery = null;
        deliveries.Setup(d => d.AddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstanciaDelivery, CancellationToken>((r, _) => delivery = r)
            .Returns(Task.CompletedTask);

        await sut.DeliverAsync(row);

        Assert.NotNull(delivery);
        Assert.Equal(SubscriptionConstanciaDelivery.OutcomeDelivered, delivery!.Outcome);
        Assert.Equal(prior.Id, delivery.EmailSendRecordId);
        Assert.Equal(SubscriptionConstancia.DeliveryStatusPending, row.DeliveryStatus);
        email.Verify(
            e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
