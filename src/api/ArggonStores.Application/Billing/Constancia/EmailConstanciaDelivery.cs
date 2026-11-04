using ArggonStores.Application.Email;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// B1 cancel acuse email delivery (#1005b / Legal).
/// Click path sends the acuse only (Disp. 954 art. 5) — not the art. 10 ter constancia.
/// Gated by <see cref="BillingOptions.ConstanciaEmailDeliveryEnabled"/> (default off).
/// Idempotent per <c>acuse:{tramiteId}:{kind}</c>; Failed retries use a new
/// <c>…:retry-{n}</c> key (Architect H8). Unknown with an operation id is reconciled by probe
/// (no re-send); Unknown without one is treated as Failed for retry (Reviewer N2).
/// Delivery outcomes are append-only <see cref="SubscriptionConstanciaDelivery"/> rows
/// with <see cref="SubscriptionConstanciaDelivery.MessageTypeAcuse"/>.
/// Art. 10 ter constancia email stays blocked by <see cref="ConstanciaArt10TerEmailGate"/>.
/// </summary>
public sealed class EmailConstanciaDelivery : IConstanciaDelivery
{
    public const string MessageType = AcuseEmailTemplates.MessageType;
    public const string ChannelLabelEmail = SubscriptionConstancia.ChannelEmail;
    public static readonly TimeSpan RetryWindow = TimeSpan.FromHours(24);

    private readonly BillingOptions _billing;
    private readonly IEmailSender _email;
    private readonly IStoreRepository _stores;
    private readonly IEmailSendRecordRepository _sendRecords;
    private readonly ISubscriptionConstanciaDeliveryRepository _deliveries;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITenantContext _tenant;
    private readonly TimeProvider _time;
    private readonly ILogger<EmailConstanciaDelivery> _logger;

    public EmailConstanciaDelivery(
        IOptions<BillingOptions> billing,
        IEmailSender email,
        IStoreRepository stores,
        IEmailSendRecordRepository sendRecords,
        ISubscriptionConstanciaDeliveryRepository deliveries,
        IUnitOfWork unitOfWork,
        ITenantContext tenant,
        TimeProvider time,
        ILogger<EmailConstanciaDelivery> logger)
    {
        _billing = billing.Value;
        _email = email;
        _stores = stores;
        _sendRecords = sendRecords;
        _deliveries = deliveries;
        _unitOfWork = unitOfWork;
        _tenant = tenant;
        _time = time;
        _logger = logger;
    }

    public static string IdempotencyKeyFor(string tramiteId, string kind) =>
        AcuseEmailTemplates.IdempotencyKeyFor(tramiteId, kind);

    public async Task DeliverAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(constancia);
        if (!_billing.ConstanciaEmailDeliveryEnabled)
            return;

        using (_tenant.RunAs(constancia.StoreId, "constancia-acuse-email-deliver"))
        {
            await DeliverCoreAsync(constancia, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task DeliverCoreAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken)
    {
        if (await _deliveries.HasDeliveredAsync(
                constancia.Id, constancia.StoreId, SubscriptionConstanciaDelivery.MessageTypeAcuse, cancellationToken)
                .ConfigureAwait(false))
            return;

        var store = await _stores.GetByIdAsync(constancia.StoreId, cancellationToken).ConfigureAwait(false);
        var to = store?.Email?.Trim();
        var now = _time.GetUtcNow().UtcDateTime;
        var baseKey = IdempotencyKeyFor(constancia.TramiteId, constancia.Kind);

        var latest = await _sendRecords.FindLatestForKeyPrefixAsync(
            constancia.StoreId, baseKey, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(to) || !to.Contains('@', StringComparison.Ordinal))
        {
            _logger.LogError(
                "Acuse email skipped: store has no usable Email store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
                constancia.StoreId,
                constancia.Id,
                constancia.Kind);

            var attempt = NextAttemptAfter(latest);
            var key = AcuseEmailTemplates.IdempotencyKeyFor(constancia.TramiteId, constancia.Kind, attempt);
            var existingForKey = attempt == 0 ? latest : null;
            if (attempt > 0)
            {
                existingForKey = await _sendRecords.FindByIdempotencyKeyAsync(
                    constancia.StoreId, key, cancellationToken).ConfigureAwait(false);
            }

            if (latest is { Status: EmailSendRecord.StatusFailed }
                && now - latest.CreatedAt > RetryWindow)
            {
                _logger.LogError(
                    "Acuse email retry window elapsed (no-email) store={StoreId} constanciaId={ConstanciaId}",
                    constancia.StoreId,
                    constancia.Id);
                return;
            }

            var failedId = await PersistSendAsync(
                existingForKey,
                constancia.StoreId,
                key,
                maskedTo: "(no-email)",
                EmailSendRecord.StatusFailed,
                now,
                providerMessageId: null,
                errorCode: "no-email",
                cancellationToken).ConfigureAwait(false);
            await TryAddDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeFailed,
                failedId,
                now,
                cancellationToken).ConfigureAwait(false);
            EmailMetrics.RecordFailed(MessageType, "no-email");
            return;
        }

        if (latest is { Status: EmailSendRecord.StatusSucceeded })
        {
            await TryAddDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeDelivered,
                latest.Id,
                now,
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (latest is { Status: EmailSendRecord.StatusUnknown }
            && !string.IsNullOrWhiteSpace(latest.ProviderMessageId))
        {
            await TryAddDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeUnknown,
                latest.Id,
                now,
                cancellationToken).ConfigureAwait(false);
            _logger.LogError(
                "Acuse email not re-sent: prior Unknown outcome store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
                constancia.StoreId,
                constancia.Id,
                constancia.Kind);
            return;
        }

        // Failed, or Unknown without operation id (start-failed): new idempotency key (H8 / N2).
        var retryAttempt = 0;
        if (latest is not null)
        {
            if (now - latest.CreatedAt > RetryWindow)
            {
                _logger.LogError(
                    "Acuse email retry window elapsed store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
                    constancia.StoreId,
                    constancia.Id,
                    constancia.Kind);
                return;
            }

            if (latest.Status is EmailSendRecord.StatusFailed
                || (latest.Status == EmailSendRecord.StatusUnknown
                    && string.IsNullOrWhiteSpace(latest.ProviderMessageId)))
            {
                retryAttempt = NextAttemptAfter(latest);
            }
        }

        var idempotencyKey = AcuseEmailTemplates.IdempotencyKeyFor(
            constancia.TramiteId, constancia.Kind, retryAttempt);
        var existing = retryAttempt == 0
            ? latest
            : await _sendRecords.FindByIdempotencyKeyAsync(
                constancia.StoreId, idempotencyKey, cancellationToken).ConfigureAwait(false);

        var masked = EmailAddressMasking.Mask(to);
        var storeName = store?.Name ?? string.Empty;
        var miUrl = string.IsNullOrWhiteSpace(_billing.PublicAppBaseUrl)
            ? AcuseEmailTemplates.DefaultMiSuscripcionPath
            : _billing.PublicAppBaseUrl.TrimEnd('/') + AcuseEmailTemplates.DefaultMiSuscripcionPath;

        var rendered = AcuseEmailComposer.Compose(
            constancia.Kind,
            constancia.TramiteId,
            storeName,
            constancia.RequestedAt,
            miUrl);

        var result = await _email.SendAsync(
            new EmailMessage
            {
                To = to,
                Subject = rendered.Subject,
                HtmlBody = rendered.HtmlBody,
                TextBody = rendered.TextBody,
                MessageType = MessageType,
                IdempotencyKey = idempotencyKey,
                StoreId = constancia.StoreId,
            },
            cancellationToken).ConfigureAwait(false);

        now = _time.GetUtcNow().UtcDateTime;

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
                cancellationToken).ConfigureAwait(false);
            await TryAddDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeDelivered,
                recordId,
                now,
                cancellationToken).ConfigureAwait(false);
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
                cancellationToken).ConfigureAwait(false);
            await TryAddDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeUnknown,
                recordId,
                now,
                cancellationToken).ConfigureAwait(false);
            _logger.LogError(
                "Acuse email AMBIGUOUS — will not re-send store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
                constancia.StoreId,
                constancia.Id,
                constancia.Kind);
            return;
        }

        var failedRecordId = await PersistSendAsync(
            existing,
            constancia.StoreId,
            idempotencyKey,
            masked,
            EmailSendRecord.StatusFailed,
            now,
            result.ProviderMessageId,
            errorCode: string.IsNullOrWhiteSpace(result.Error) ? "send-failed" : result.Error!,
            cancellationToken).ConfigureAwait(false);
        await TryAddDeliveryAsync(
            constancia,
            SubscriptionConstanciaDelivery.OutcomeFailed,
            failedRecordId,
            now,
            cancellationToken).ConfigureAwait(false);
        _logger.LogError(
            "Acuse email failed store={StoreId} constanciaId={ConstanciaId} kind={Kind} code={Code}",
            constancia.StoreId,
            constancia.Id,
            constancia.Kind,
            EmailMetrics.BoundErrorCode(result.Error));
    }

    private static int NextAttemptAfter(EmailSendRecord? latest)
    {
        if (latest is null)
            return 0;
        return AcuseEmailTemplates.ParseRetryAttempt(latest.IdempotencyKey) + 1;
    }

    private async Task TryAddDeliveryAsync(
        SubscriptionConstancia constancia,
        string outcome,
        Guid? emailSendRecordId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        if (outcome == SubscriptionConstanciaDelivery.OutcomeDelivered
            && await _deliveries.HasDeliveredAsync(
                    constancia.Id, constancia.StoreId, SubscriptionConstanciaDelivery.MessageTypeAcuse, cancellationToken)
                .ConfigureAwait(false))
            return;

        var latest = await _deliveries.FindLatestAsync(
                constancia.Id, constancia.StoreId, SubscriptionConstanciaDelivery.MessageTypeAcuse, cancellationToken)
            .ConfigureAwait(false);
        if (latest is not null && latest.Outcome == outcome && latest.EmailSendRecordId == emailSendRecordId)
            return;

        var row = SubscriptionConstanciaDelivery.Create(
            constancia.Id,
            constancia.StoreId,
            SubscriptionConstanciaDelivery.ChannelEmail,
            outcome,
            occurredAtUtc,
            SubscriptionConstanciaDelivery.MessageTypeAcuse,
            emailSendRecordId);

        // Architect H2: SQLSTATE 23505 handled in Infrastructure TryAddAsync.
        var inserted = await _deliveries.TryAddAsync(row, cancellationToken).ConfigureAwait(false);
        if (!inserted)
        {
            _logger.LogInformation(
                "Acuse delivery unique conflict ignored constanciaId={ConstanciaId} store={StoreId}",
                constancia.Id,
                constancia.StoreId);
        }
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
            await _sendRecords.AddAsync(row, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            existing.ApplyOutcome(status, now, providerMessageId, errorCode);
            row = existing;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return row.Id;
    }
}
