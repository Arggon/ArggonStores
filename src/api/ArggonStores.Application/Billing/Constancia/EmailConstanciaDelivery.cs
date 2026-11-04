using ArggonStores.Application.Email;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// B1 cancel acuse + B2 constancia email delivery (#1005b).
/// Gated by <see cref="BillingOptions.ConstanciaEmailDeliveryEnabled"/> (default off).
/// Idempotent per <c>constancia-acuse:{tramiteId}:{kind}</c>; never re-sends on Unknown.
/// Delivery outcomes are append-only rows on <see cref="SubscriptionConstanciaDelivery"/> —
/// the constancia itself stays SELECT/INSERT only.
/// </summary>
public sealed class EmailConstanciaDelivery : IConstanciaDelivery
{
    public const string MessageType = "constancia-acuse";
    public const string ChannelLabelEmail = SubscriptionConstancia.ChannelEmail;

    private readonly BillingOptions _billing;
    private readonly IEmailSender _email;
    private readonly IConstanciaTemplateRenderer _renderer;
    private readonly IStoreRepository _stores;
    private readonly IEmailSendRecordRepository _sendRecords;
    private readonly ISubscriptionConstanciaDeliveryRepository _deliveries;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _time;
    private readonly ILogger<EmailConstanciaDelivery> _logger;

    public EmailConstanciaDelivery(
        IOptions<BillingOptions> billing,
        IEmailSender email,
        IConstanciaTemplateRenderer renderer,
        IStoreRepository stores,
        IEmailSendRecordRepository sendRecords,
        ISubscriptionConstanciaDeliveryRepository deliveries,
        IUnitOfWork unitOfWork,
        TimeProvider time,
        ILogger<EmailConstanciaDelivery> logger)
    {
        _billing = billing.Value;
        _email = email;
        _renderer = renderer;
        _stores = stores;
        _sendRecords = sendRecords;
        _deliveries = deliveries;
        _unitOfWork = unitOfWork;
        _time = time;
        _logger = logger;
    }

    public static string IdempotencyKeyFor(string tramiteId, string kind) =>
        $"{MessageType}:{tramiteId.Trim()}:{kind.Trim()}";

    public async Task DeliverAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(constancia);
        if (!_billing.ConstanciaEmailDeliveryEnabled)
            return;

        if (await _deliveries.HasDeliveredAsync(constancia.Id, constancia.StoreId, cancellationToken))
            return;

        var store = await _stores.GetByIdAsync(constancia.StoreId, cancellationToken);
        var to = store?.Email?.Trim();
        if (string.IsNullOrWhiteSpace(to) || !to.Contains('@', StringComparison.Ordinal))
        {
            _logger.LogError(
                "Constancia email skipped: store has no usable Email store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
                constancia.StoreId,
                constancia.Id,
                constancia.Kind);
            return;
        }

        var idempotencyKey = IdempotencyKeyFor(constancia.TramiteId, constancia.Kind);
        var existing = await _sendRecords.FindByIdempotencyKeyAsync(
            constancia.StoreId, idempotencyKey, cancellationToken);

        if (existing is { Status: EmailSendRecord.StatusSucceeded })
        {
            await EnsureDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeDelivered,
                existing.Id,
                cancellationToken);
            return;
        }

        if (existing is { Status: EmailSendRecord.StatusUnknown })
        {
            await EnsureDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeUnknown,
                existing.Id,
                cancellationToken);
            _logger.LogError(
                "Constancia email not re-sent: prior Unknown outcome store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
                constancia.StoreId,
                constancia.Id,
                constancia.Kind);
            return;
        }

        var masked = EmailAddressMasking.Mask(to);
        var storeName = store?.Name ?? string.Empty;
        var body = _renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = constancia.TramiteId,
            StoreId = constancia.StoreId,
            StoreName = storeName,
            Kind = constancia.Kind,
            RequestedAtUtc = constancia.RequestedAt,
            DecidedAtUtc = constancia.RequestedAt,
            KindIsBaja = constancia.Kind == SubscriptionCancelReasons.Baja,
            KindIsArrepentimiento = constancia.Kind == SubscriptionCancelReasons.Arrepentimiento,
            HasDeliveryChannel = true,
            ChannelLabel = ChannelLabelEmail,
            MaskedEmail = masked,
        });

        // Plain-text = rendered markdown body (no HTML conversion in this PR).
        var html = "<pre style=\"font-family:inherit;white-space:pre-wrap\">"
            + System.Net.WebUtility.HtmlEncode(body)
            + "</pre>";

        var subject = constancia.Kind == SubscriptionCancelReasons.Arrepentimiento
            ? $"Constancia de Arrepentimiento — {constancia.TramiteId}"
            : $"Constancia de Baja — {constancia.TramiteId}";

        var result = await _email.SendAsync(
            new EmailMessage
            {
                To = to,
                Subject = subject,
                HtmlBody = html,
                TextBody = body,
                MessageType = MessageType,
                IdempotencyKey = idempotencyKey,
                StoreId = constancia.StoreId,
            },
            cancellationToken);

        var now = _time.GetUtcNow().UtcDateTime;

        if (result.Succeeded)
        {
            var recordId = await PersistSendAsync(
                existing,
                constancia.StoreId,
                idempotencyKey,
                masked,
                EmailSendRecord.StatusSucceeded,
                now,
                result.ProviderMessageId,
                errorCode: null,
                cancellationToken);
            await AddDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeDelivered,
                recordId,
                now,
                cancellationToken);
            return;
        }

        if (result.Ambiguous)
        {
            var recordId = await PersistSendAsync(
                existing,
                constancia.StoreId,
                idempotencyKey,
                masked,
                EmailSendRecord.StatusUnknown,
                now,
                result.ProviderMessageId,
                errorCode: "ambiguous",
                cancellationToken);
            await AddDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeUnknown,
                recordId,
                now,
                cancellationToken);

            _logger.LogError(
                "Constancia email AMBIGUOUS — will not re-send store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
                constancia.StoreId,
                constancia.Id,
                constancia.Kind);
            return;
        }

        var failedId = await PersistSendAsync(
            existing,
            constancia.StoreId,
            idempotencyKey,
            masked,
            EmailSendRecord.StatusFailed,
            now,
            result.ProviderMessageId,
            errorCode: "send-failed",
            cancellationToken);
        await AddDeliveryAsync(
            constancia,
            SubscriptionConstanciaDelivery.OutcomeFailed,
            failedId,
            now,
            cancellationToken);

        _logger.LogError(
            "Constancia email failed store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
            constancia.StoreId,
            constancia.Id,
            constancia.Kind);
    }

    private async Task EnsureDeliveryAsync(
        SubscriptionConstancia constancia,
        string outcome,
        Guid emailSendRecordId,
        CancellationToken cancellationToken)
    {
        if (outcome == SubscriptionConstanciaDelivery.OutcomeDelivered
            && await _deliveries.HasDeliveredAsync(constancia.Id, constancia.StoreId, cancellationToken))
            return;

        var latest = await _deliveries.FindLatestAsync(constancia.Id, constancia.StoreId, cancellationToken);
        if (latest is not null && latest.Outcome == outcome)
            return;

        await AddDeliveryAsync(
            constancia,
            outcome,
            emailSendRecordId,
            _time.GetUtcNow().UtcDateTime,
            cancellationToken);
    }

    private async Task AddDeliveryAsync(
        SubscriptionConstancia constancia,
        string outcome,
        Guid? emailSendRecordId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var row = SubscriptionConstanciaDelivery.Create(
            constancia.Id,
            constancia.StoreId,
            SubscriptionConstanciaDelivery.ChannelEmail,
            outcome,
            occurredAtUtc,
            emailSendRecordId);
        await _deliveries.AddAsync(row, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<Guid> PersistSendAsync(
        EmailSendRecord? existing,
        Guid storeId,
        string idempotencyKey,
        string maskedTo,
        string status,
        DateTime now,
        string? providerMessageId,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        EmailSendRecord row;
        if (existing is null)
        {
            row = EmailSendRecord.Create(
                storeId,
                idempotencyKey,
                MessageType,
                maskedTo,
                status,
                now,
                providerMessageId,
                errorCode);
            await _sendRecords.AddAsync(row, cancellationToken);
        }
        else
        {
            existing.ApplyOutcome(status, now, providerMessageId, errorCode);
            row = existing;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return row.Id;
    }
}
