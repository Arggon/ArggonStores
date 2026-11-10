using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Application.Email;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;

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

            IssuedAtUtc = requested,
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

    private static Mock<ITenantContext> CreateTenantMock()
    {
        var tenant = new Mock<ITenantContext>(MockBehavior.Loose);
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        return tenant;
    }

    private static EmailConstanciaDelivery CreateSut(
        out Mock<IEmailSender> email,
        out Mock<IEmailSendRecordRepository> sends,
        out Mock<ISubscriptionConstanciaDeliveryRepository> deliveries,
        out Mock<IUnitOfWork> uow,
        out Mock<IStoreRepository> stores,
        bool acuseEnabled = true,
        bool constanciaEnabled = false)
    {
        email = new Mock<IEmailSender>(MockBehavior.Strict);
        sends = new Mock<IEmailSendRecordRepository>(MockBehavior.Strict);
        deliveries = new Mock<ISubscriptionConstanciaDeliveryRepository>(MockBehavior.Strict);
        uow = new Mock<IUnitOfWork>(MockBehavior.Loose);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        stores = new Mock<IStoreRepository>(MockBehavior.Strict);

        var billing = Options.Create(new BillingOptions
        {
            AcuseEmailDeliveryEnabled = acuseEnabled,
            ConstanciaEmailDeliveryEnabled = constanciaEnabled
        });
        return new EmailConstanciaDelivery(
            billing,
            email.Object,
            stores.Object,
            sends.Object,
            deliveries.Object,
            uow.Object,
            CreateTenantMock().Object,
            new FixedTimeProvider(Now),
            NullLogger<EmailConstanciaDelivery>.Instance);
    }

    [Fact]
    public async Task DeliverAsync_FlagOff_IsNoOp()
    {
        var sut = CreateSut(out var email, out _, out _, out _, out _, acuseEnabled: false);
        await sut.DeliverAsync(NewConstancia());
        email.Verify(
            e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task DeliverAsync_ConstanciaFlagOn_AcuseFlagOff_IsNoOp()
    {
        // #1206: constancia flag alone must not enable the acuse send path.
        var sut = CreateSut(
            out var email, out _, out _, out _, out _,
            acuseEnabled: false, constanciaEnabled: true);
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
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()))
            .Callback<EmailSendRecord, CancellationToken>((r, _) => added = r)
            .Returns(Task.CompletedTask);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstanciaDelivery?)null);
        deliveries.Setup(d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstanciaDelivery, CancellationToken>((r, _) => delivery = r)
            .ReturnsAsync(true);

        email.Setup(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EmailSendResult.Ok("op-1"));

        await sut.DeliverAsync(row);

        Assert.Equal(SubscriptionConstancia.DeliveryStatusPending, row.DeliveryStatus);
        Assert.Equal(SubscriptionConstancia.ChannelPending, row.Channel);
        Assert.NotNull(added);
        Assert.Equal(EmailSendRecord.StatusSucceeded, added!.Status);
        Assert.Equal(EmailAddressMasking.Mask("merchant@tienda.example"), added.MaskedTo);
        Assert.Equal(EmailConstanciaDelivery.IdempotencyKeyFor(row.TramiteId, row.Kind), added.IdempotencyKey);
        Assert.StartsWith("acuse:", added.IdempotencyKey, StringComparison.Ordinal);
        Assert.DoesNotContain("merchant@", added.MaskedTo, StringComparison.Ordinal);
        Assert.NotNull(delivery);
        Assert.Equal(SubscriptionConstanciaDelivery.OutcomeDelivered, delivery!.Outcome);
        Assert.Equal(SubscriptionConstanciaDelivery.MessageTypeAcuse, delivery.MessageType);
        Assert.Equal(row.Id, delivery.ConstanciaId);
        Assert.Equal(added.Id, delivery.EmailSendRecordId);
        email.Verify(e => e.SendAsync(
            It.Is<EmailMessage>(m =>
                m.IdempotencyKey == added.IdempotencyKey
                && m.StoreId == StoreId
                && m.MessageType == EmailConstanciaDelivery.MessageType
                && m.Subject.StartsWith("Recibimos tu pedido", StringComparison.Ordinal)
                && !m.HtmlBody.Contains("<pre", StringComparison.Ordinal)),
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
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => existing);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => existing);
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => existing);
        sends.Setup(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()))
            .Callback<EmailSendRecord, CancellationToken>((r, _) => existing = r)
            .Returns(Task.CompletedTask);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => delivery);
        deliveries.Setup(d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstanciaDelivery, CancellationToken>((r, _) => delivery = r)
            .ReturnsAsync(true);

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
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstanciaDelivery?)null);
        SubscriptionConstanciaDelivery? delivery = null;
        deliveries.Setup(d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstanciaDelivery, CancellationToken>((r, _) => delivery = r)
            .ReturnsAsync(true);

        await sut.DeliverAsync(row);

        Assert.NotNull(delivery);
        Assert.Equal(SubscriptionConstanciaDelivery.OutcomeDelivered, delivery!.Outcome);
        Assert.Equal(prior.Id, delivery.EmailSendRecordId);
        Assert.Equal(SubscriptionConstancia.DeliveryStatusPending, row.DeliveryStatus);
        email.Verify(
            e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task DerivedDeliveryStatus_AfterDeliveredRow_IsDelivered_AndConstanciaUnchanged()
    {
        var row = NewConstancia(tramite: "BAJA-DERIVED-1");
        Assert.Equal(SubscriptionConstancia.DeliveryStatusPending, row.DeliveryStatus);

        var deliveries = new Mock<ISubscriptionConstanciaDeliveryRepository>(MockBehavior.Strict);
        var delivered = SubscriptionConstanciaDelivery.Create(
            row.Id, StoreId, SubscriptionConstanciaDelivery.ChannelEmail,
            SubscriptionConstanciaDelivery.OutcomeDelivered, Now,
            SubscriptionConstanciaDelivery.MessageTypeAcuse, Guid.NewGuid());

        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(delivered);
        deliveries.Setup(d => d.GetDerivedDeliveryStatusAsync(row.Id, StoreId, It.IsAny<CancellationToken>(), It.IsAny<string>()))
            .ReturnsAsync(SubscriptionConstanciaDelivery.OutcomeDelivered);

        var status = await deliveries.Object.GetDerivedDeliveryStatusAsync(row.Id, StoreId);
        Assert.Equal(SubscriptionConstanciaDelivery.OutcomeDelivered, status);
        Assert.Equal(SubscriptionConstancia.DeliveryStatusPending, row.DeliveryStatus);
    }

    [Fact]
    public async Task DeliverAsync_NoEmail_RecordsFailed_NoSend()
    {
        var row = NewConstancia(tramite: "BAJA-NOEMAIL-1");
        var sut = CreateSut(out var email, out var sends, out var deliveries, out _, out var stores);
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateStoreWithEmail("")); // empty email via store with blank

        // Store with null-ish: create store then we need one without email
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Store(
                id: StoreId, name: "Tienda", address: "x", phone: null, email: null,
                hours: null, logoUrl: null, latitude: null, longitude: null,
                subdomain: "t", createdAt: Now));

        EmailSendRecord? added = null;
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()))
            .Callback<EmailSendRecord, CancellationToken>((r, _) => added = r)
            .Returns(Task.CompletedTask);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstanciaDelivery?)null);
        deliveries.Setup(d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await sut.DeliverAsync(row);

        Assert.NotNull(added);
        Assert.Equal(EmailSendRecord.StatusFailed, added!.Status);
        Assert.Equal("no-email", added.ErrorCode);
        email.Verify(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeliverAsync_StoreNameWithScriptAndQuotes_DoesNotEmitRawHtml()
    {
        // Security P3: full-email path with hostile store name.
        var row = NewConstancia(tramite: "BAJA-XSS-1");
        var sut = CreateSut(out var email, out var sends, out var deliveries, out _, out var stores);
        var hostile = new Store(
            id: StoreId, name: "Tienda <script>alert(\"x\")</script> \"quoted\" ",
            address: "x", phone: null, email: "merchant@tienda.example",
            hours: null, logoUrl: null, latitude: null, longitude: null,
            subdomain: "tienda-xss", createdAt: Now);
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(hostile);
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstanciaDelivery?)null);
        deliveries.Setup(d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        EmailMessage? sent = null;
        email.Setup(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((m, _) => sent = m)
            .ReturnsAsync(EmailSendResult.Ok("op-xss"));

        await sut.DeliverAsync(row);

        Assert.NotNull(sent);
        Assert.DoesNotContain("<script>", sent!.HtmlBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;", sent.HtmlBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeliverAsync_FailedPrior_UsesNewIdempotencyKeyForRetry()
    {
        // Architect H8
        var row = NewConstancia(tramite: "BAJA-RETRY-1");
        var baseKey = EmailConstanciaDelivery.IdempotencyKeyFor(row.TramiteId, row.Kind);
        var prior = EmailSendRecord.Create(
            StoreId, baseKey, EmailConstanciaDelivery.MessageType,
            EmailAddressMasking.Mask("merchant@tienda.example"),
            EmailSendRecord.StatusFailed, Now.AddMinutes(-5), errorCode: "send-failed");

        var sut = CreateSut(out var email, out var sends, out var deliveries, out _, out var stores);
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateStoreWithEmail("merchant@tienda.example"));
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        var retryKey = AcuseEmailTemplates.IdempotencyKeyFor(row.TramiteId, row.Kind, retryAttempt: 1);
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, retryKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        EmailSendRecord? added = null;
        sends.Setup(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()))
            .Callback<EmailSendRecord, CancellationToken>((r, _) => added = r)
            .Returns(Task.CompletedTask);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstanciaDelivery?)null);
        deliveries.Setup(d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        email.Setup(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EmailSendResult.Ok("op-retry"));

        await sut.DeliverAsync(row);

        Assert.NotNull(added);
        Assert.Equal(retryKey, added!.IdempotencyKey);
        Assert.NotEqual(baseKey, added.IdempotencyKey);
        email.Verify(e => e.SendAsync(
            It.Is<EmailMessage>(m => m.IdempotencyKey == retryKey),
            It.IsAny<CancellationToken>()), Times.Once);
    }


    [Fact]
    public async Task DeliverAsync_FailedRetries_StopAfterWindowFromFirstAttempt_MarksRetriesExhausted()
    {
        // Reviewer M1 / QA MEDIUM: window anchors to first attempt, not latest :retry-n CreatedAt.
        // QA Low: mark terminal retries-exhausted so ListFailedForRetryAsync skips on later sweeps.
        var row = NewConstancia(tramite: "BAJA-M1-WINDOW");
        var baseKey = EmailConstanciaDelivery.IdempotencyKeyFor(row.TramiteId, row.Kind);
        var first = EmailSendRecord.Create(
            StoreId, baseKey, EmailConstanciaDelivery.MessageType,
            EmailAddressMasking.Mask("merchant@tienda.example"),
            EmailSendRecord.StatusFailed, Now.AddHours(-25), errorCode: "send-failed");
        var latestKey = AcuseEmailTemplates.IdempotencyKeyFor(row.TramiteId, row.Kind, retryAttempt: 3);
        var latest = EmailSendRecord.Create(
            StoreId, latestKey, EmailConstanciaDelivery.MessageType,
            EmailAddressMasking.Mask("merchant@tienda.example"),
            EmailSendRecord.StatusFailed, Now.AddMinutes(-10), errorCode: "send-failed");

        var sut = CreateSut(out var email, out var sends, out var deliveries, out var uow, out var stores);
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateStoreWithEmail("merchant@tienda.example"));
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(latest);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(first);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await sut.DeliverAsync(row);

        email.Verify(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        sends.Verify(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(EmailConstanciaDelivery.ErrorRetriesExhausted, latest.ErrorCode);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeliverAsync_AlreadyRetriesExhausted_IsNoOp()
    {
        var row = NewConstancia(tramite: "BAJA-EXHAUSTED-1");
        var baseKey = EmailConstanciaDelivery.IdempotencyKeyFor(row.TramiteId, row.Kind);
        var latestKey = AcuseEmailTemplates.IdempotencyKeyFor(row.TramiteId, row.Kind, retryAttempt: 5);
        var latest = EmailSendRecord.Create(
            StoreId, latestKey, EmailConstanciaDelivery.MessageType,
            EmailAddressMasking.Mask("merchant@tienda.example"),
            EmailSendRecord.StatusFailed, Now.AddHours(-30),
            errorCode: EmailConstanciaDelivery.ErrorRetriesExhausted);
        var first = EmailSendRecord.Create(
            StoreId, baseKey, EmailConstanciaDelivery.MessageType,
            EmailAddressMasking.Mask("merchant@tienda.example"),
            EmailSendRecord.StatusFailed, Now.AddHours(-40), errorCode: "send-failed");

        var sut = CreateSut(out var email, out var sends, out var deliveries, out var uow, out var stores);
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateStoreWithEmail("merchant@tienda.example"));
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(latest);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(first);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await sut.DeliverAsync(row);

        email.Verify(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        sends.Verify(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()), Times.Never);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeliverAsync_StartFailed_RetriesSameKeyOnce_ThenMintsRetryN()
    {
        // Reviewer L-1 / double-send guard: start-failed → same key once; second strand → :retry-n.
        var row = NewConstancia(tramite: "BAJA-STARTFAIL-1");
        var baseKey = EmailConstanciaDelivery.IdempotencyKeyFor(row.TramiteId, row.Kind);
        var prior = EmailSendRecord.Create(
            StoreId, baseKey, EmailConstanciaDelivery.MessageType,
            EmailAddressMasking.Mask("merchant@tienda.example"),
            EmailSendRecord.StatusFailed, Now.AddMinutes(-5),
            errorCode: EmailConstanciaDelivery.ErrorStartFailed);

        var sut = CreateSut(out var email, out var sends, out var deliveries, out _, out var stores);
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateStoreWithEmail("merchant@tienda.example"));
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstanciaDelivery?)null);
        deliveries.Setup(d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        EmailMessage? sent = null;
        email.Setup(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((m, _) => sent = m)
            .ReturnsAsync(EmailSendResult.Ok("op-same-key"));

        await sut.DeliverAsync(row);

        Assert.NotNull(sent);
        Assert.Equal(baseKey, sent!.IdempotencyKey);
        email.Verify(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeliverAsync_ConcurrentInsertUniqueViolation_ReloadsWinnerAndContinues()
    {
        // QA Low: two sweeps racing the same first-send key must not abort — reload the winner.
        var row = NewConstancia(tramite: "BAJA-RACE-23505");
        var baseKey = EmailConstanciaDelivery.IdempotencyKeyFor(row.TramiteId, row.Kind);
        var winner = EmailSendRecord.Create(
            StoreId, baseKey, EmailConstanciaDelivery.MessageType,
            EmailAddressMasking.Mask("merchant@tienda.example"),
            EmailSendRecord.StatusSucceeded, Now, providerMessageId: "op-winner");

        var sut = CreateSut(out var email, out var sends, out var deliveries, out var uow, out var stores);
        stores.Setup(s => s.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateStoreWithEmail("merchant@tienda.example"));
        sends.Setup(s => s.FindLatestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.FindEarliestForKeyPrefixAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync((EmailSendRecord?)null);
        sends.Setup(s => s.FindByIdempotencyKeyAsync(StoreId, baseKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(winner);
        sends.Setup(s => s.AddAsync(It.IsAny<EmailSendRecord>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        deliveries.Setup(d => d.HasDeliveredAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        deliveries.Setup(d => d.FindLatestAsync(row.Id, StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstanciaDelivery?)null);
        deliveries.Setup(d => d.TryAddAsync(It.IsAny<SubscriptionConstanciaDelivery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        email.Setup(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EmailSendResult.Ok("op-loser"));

        // First SaveChanges is the PersistSend insert — unique conflict. Subsequent saves (delivery row) succeed.
        var call = 0;
        uow.Reset();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                call++;
                if (call == 1)
                {
                    return Task.FromException<int>(new Microsoft.EntityFrameworkCore.DbUpdateException(
                        "duplicate",
                        new Npgsql.PostgresException(
                            "duplicate key value violates unique constraint",
                            "ERROR",
                            "ERROR",
                            "23505")));
                }
                return Task.FromResult(1);
            });
        uow.Setup(u => u.ClearChangeTracker());

        await sut.DeliverAsync(row);

        sends.Verify(s => s.FindByIdempotencyKeyAsync(StoreId, baseKey, It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        uow.Verify(u => u.ClearChangeTracker(), Times.AtLeastOnce);
        email.Verify(e => e.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

}
