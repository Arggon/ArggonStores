using ArggonStores.Application.Email;
using Microsoft.EntityFrameworkCore;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Constancia;












public sealed class EmailConstanciaDelivery : IConstanciaDelivery
{
    public const string MessageType = AcuseEmailTemplates.MessageType;
    public const string ChannelLabelEmail = SubscriptionConstancia.ChannelEmail;
    public static readonly TimeSpan RetryWindow = TimeSpan.FromHours(24);


    public const int MaxRetryAttempts = 5;

    public const string ErrorNoEmail = "no-email";
    public const string ErrorStartFailed = "start-failed";
    public const string ErrorStartFailedRetried = "start-failed-retried";

    public const string ErrorRetriesExhausted = "retries-exhausted";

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
        if (!_billing.AcuseEmailDeliveryEnabled)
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
        var earliest = await _sendRecords.FindEarliestForKeyPrefixAsync(
            constancia.StoreId, baseKey, cancellationToken).ConfigureAwait(false);


        var windowStart = earliest?.CreatedAt ?? constancia.CreatedAt;
        var windowElapsed = now - windowStart > RetryWindow;

        if (string.IsNullOrWhiteSpace(to) || !to.Contains('@', StringComparison.Ordinal))
        {
            _logger.LogError(
                "Acuse email skipped: store has no usable Email store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
                constancia.StoreId,
                constancia.Id,
                constancia.Kind);


            if (latest is { Status: EmailSendRecord.StatusFailed, ErrorCode: ErrorNoEmail })
                return;

            var key = baseKey;
            var existingForKey = latest is not null && latest.IdempotencyKey == key ? latest : null;
            var failedId = await PersistSendAsync(
                existingForKey,
                constancia.StoreId,
                key,
                maskedTo: "(no-email)",
                EmailSendRecord.StatusFailed,
                now,
                providerMessageId: null,
                errorCode: ErrorNoEmail,
                cancellationToken).ConfigureAwait(false);
            await TryAddDeliveryAsync(
                constancia,
                SubscriptionConstanciaDelivery.OutcomeFailed,
                failedId,
                now,
                cancellationToken).ConfigureAwait(false);
            EmailMetrics.RecordFailed(MessageType, ErrorNoEmail);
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


        var retryAttempt = 0;
        var sameKeyStartFailedRetry = false;
        EmailSendRecord? existing = null;

        if (latest is not null)
        {
            if (windowElapsed)
            {
                await MarkRetriesExhaustedAsync(
                    latest, constancia, to!, now, "retry-window-elapsed", cancellationToken)
                    .ConfigureAwait(false);
                return;
            }

            var priorAttempt = AcuseEmailTemplates.ParseRetryAttempt(latest.IdempotencyKey);
            var isFailedOrStranded =
                latest.Status is EmailSendRecord.StatusFailed
                || (latest.Status == EmailSendRecord.StatusUnknown
                    && string.IsNullOrWhiteSpace(latest.ProviderMessageId));

            if (isFailedOrStranded)
            {

                if (string.Equals(latest.ErrorCode, ErrorStartFailed, StringComparison.Ordinal)
                    || (latest.Status == EmailSendRecord.StatusUnknown
                        && string.IsNullOrWhiteSpace(latest.ProviderMessageId)
                        && string.IsNullOrWhiteSpace(latest.ErrorCode)))
                {
                    sameKeyStartFailedRetry = true;
                    retryAttempt = priorAttempt;
                    existing = latest;
                }
                else
                {
                    if (priorAttempt >= MaxRetryAttempts)
                    {
                        await MarkRetriesExhaustedAsync(
                            latest, constancia, to!, now, "retry-cap-reached", cancellationToken)
                            .ConfigureAwait(false);
                        return;
                    }

                    retryAttempt = NextAttemptAfter(latest);
                }
            }
        }

        var idempotencyKey = AcuseEmailTemplates.IdempotencyKeyFor(
            constancia.TramiteId, constancia.Kind, retryAttempt);
        if (!sameKeyStartFailedRetry)
        {
            existing = retryAttempt == 0
                ? (latest is not null && latest.IdempotencyKey == idempotencyKey ? latest : null)
                : await _sendRecords.FindByIdempotencyKeyAsync(
                    constancia.StoreId, idempotencyKey, cancellationToken).ConfigureAwait(false);
        }

        if (retryAttempt > 0 || sameKeyStartFailedRetry)
            EmailMetrics.RecordRetried(MessageType, latest?.ErrorCode ?? "send-failed");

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


            if (sameKeyStartFailedRetry && string.IsNullOrWhiteSpace(result.ProviderMessageId))
            {
                var strandedId = await PersistSendAsync(
                    existing,
                    constancia.StoreId,
                    idempotencyKey,
                    masked,
                    EmailSendRecord.StatusFailed,
                    now,
                    providerMessageId: null,
                    errorCode: ErrorStartFailedRetried,
                    cancellationToken).ConfigureAwait(false);
                await TryAddDeliveryAsync(
                    constancia,
                    SubscriptionConstanciaDelivery.OutcomeFailed,
                    strandedId,
                    now,
                    cancellationToken).ConfigureAwait(false);
                _logger.LogError(
                    "Acuse email start-failed same-key retry still stranded store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
                    constancia.StoreId,
                    constancia.Id,
                    constancia.Kind);
                return;
            }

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

        var failCode = string.IsNullOrWhiteSpace(result.Error) ? "send-failed" : result.Error!;
        if (sameKeyStartFailedRetry)
            failCode = ErrorStartFailedRetried;

        var failedRecordId = await PersistSendAsync(
            existing,
            constancia.StoreId,
            idempotencyKey,
            masked,
            EmailSendRecord.StatusFailed,
            now,
            result.ProviderMessageId,
            errorCode: failCode,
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
            EmailMetrics.BoundErrorCode(failCode));
    }

    private static bool IsRetriesExhausted(EmailSendRecord? latest) =>
        latest is { Status: EmailSendRecord.StatusFailed, ErrorCode: ErrorRetriesExhausted };






    private async Task MarkRetriesExhaustedAsync(
        EmailSendRecord latest,
        SubscriptionConstancia constancia,
        string to,
        DateTime now,
        string metricReason,
        CancellationToken cancellationToken)
    {
        if (IsRetriesExhausted(latest))
            return;


        var priorCause = string.IsNullOrWhiteSpace(latest.ErrorCode) || latest.ErrorCode == ErrorRetriesExhausted
            ? metricReason
            : latest.ErrorCode!;

        _logger.LogError(
            "Acuse email retries exhausted ({Reason}) prior={Prior} store={StoreId} constanciaId={ConstanciaId} kind={Kind}",
            metricReason,
            EmailMetrics.BoundErrorCode(priorCause),
            constancia.StoreId,
            constancia.Id,
            constancia.Kind);

        var masked = EmailAddressMasking.Mask(to);
        await PersistSendAsync(
            latest,
            constancia.StoreId,
            latest.IdempotencyKey,
            masked,
            EmailSendRecord.StatusFailed,
            now,
            providerMessageId: latest.ProviderMessageId,
            errorCode: ErrorRetriesExhausted,
            cancellationToken).ConfigureAwait(false);
        EmailMetrics.RecordFailed(MessageType, EmailMetrics.BoundErrorCode(priorCause));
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
            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {

                _unitOfWork.ClearChangeTracker();
                var winner = await _sendRecords.FindByIdempotencyKeyAsync(
                    storeId, idempotencyKey, cancellationToken).ConfigureAwait(false);
                if (winner is null)
                    throw;
                return winner.Id;
            }
            return row.Id;
        }

        existing.ApplyOutcome(status, now, providerMessageId, errorCode);
        row = existing;
        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return row.Id;
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            var prop = e.GetType().GetProperty("SqlState");
            if (prop?.GetValue(e) is string state && state == "23505")
                return true;
        }
        return false;
    }
}
