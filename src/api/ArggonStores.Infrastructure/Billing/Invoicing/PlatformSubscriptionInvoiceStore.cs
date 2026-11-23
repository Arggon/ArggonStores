using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Fiscal;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Infrastructure.Billing.Invoicing;





public sealed class PlatformSubscriptionInvoiceStore : IPlatformSubscriptionInvoiceStore
{
    private const int ObservationsMaxLength = 2048;

    private readonly PosDbContext _db;
    private readonly IReceptorProfileRepository _receptors;
    private readonly IReceptorConditionCatalog _conditions;
    private readonly IOptionsMonitor<BillingReceptorOptions> _receptorOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PlatformSubscriptionInvoiceStore> _logger;

    public PlatformSubscriptionInvoiceStore(
        PosDbContext db,
        IReceptorProfileRepository receptors,
        IReceptorConditionCatalog conditions,
        IOptionsMonitor<BillingReceptorOptions> receptorOptions,
        TimeProvider? timeProvider = null,
        ILogger<PlatformSubscriptionInvoiceStore>? logger = null)
    {
        _db = db;
        _receptors = receptors;
        _conditions = conditions;
        _receptorOptions = receptorOptions;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<PlatformSubscriptionInvoiceStore>.Instance;
    }

    public Task<PlatformSubscriptionInvoice?> FindByHookIdAsync(
        Guid hookId,
        CancellationToken cancellationToken = default) =>
        _db.PlatformSubscriptionInvoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.SubscriptionInvoiceHookId == hookId, cancellationToken);

    public async Task<PlatformSubscriptionInvoiceContext> LoadContextAsync(
        Guid storeId,
        Guid storeSubscriptionId,
        string authorizedPaymentId,
        CancellationToken cancellationToken = default)
    {
        var chargeId = await _db.SubscriptionCharges
            .AsNoTracking()
            .Where(c => c.StoreId == storeId && c.ProviderPaymentId == authorizedPaymentId)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var period = await _db.StoreSubscriptions
            .AsNoTracking()
            .Where(s => s.Id == storeSubscriptionId && s.StoreId == storeId)
            .Select(s => new { s.CurrentPeriodStart, s.CurrentPeriodEnd })
            .FirstOrDefaultAsync(cancellationToken);




        var profile = await _receptors.GetAsync(storeId, cancellationToken);
        var conditions = await _conditions.GetAsync(cancellationToken);
        var receiver = ReceptorInvoiceReceiverResolver.Resolve(profile, conditions, _receptorOptions.CurrentValue);

        return new PlatformSubscriptionInvoiceContext(
            chargeId,
            receiver,
            period?.CurrentPeriodStart is { } start ? DateOnly.FromDateTime(start) : null,
            period?.CurrentPeriodEnd is { } end ? DateOnly.FromDateTime(end) : null);
    }

    public async Task<bool> TryAddAsync(
        PlatformSubscriptionInvoice invoice,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        _db.PlatformSubscriptionInvoices.Add(invoice);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            _db.Entry(invoice).State = EntityState.Detached;
            return false;
        }
    }

    public async Task MarkAuthorizedAsync(
        Guid invoiceId,
        PlatformInvoiceAuthorization authorization,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(authorization);



        var arcaRequestXml = ArcaAuthorizeXmlArchive.SanitizeOrNullForStore(
            authorization.ArcaRequestXml, _logger, "ArcaRequestXml", invoiceId);
        var arcaResponseXml = ArcaAuthorizeXmlArchive.SanitizeOrNullForStore(
            authorization.ArcaResponseXml, _logger, "ArcaResponseXml", invoiceId);



        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            SELECT public.platform_subscription_invoice_mark_authorized(
                {invoiceId},
                {authorization.Cae},
                {authorization.CaeFchVto},
                {authorization.CbteFch},
                {authorization.QrJson},
                {authorization.QrUrl},
                {authorization.PdfBlobUri},
                {arcaRequestXml},
                {arcaResponseXml},
                {authorization.ArcaResultCode},
                {Truncate(authorization.Observations)})
            """,
            cancellationToken);
    }

    public Task MarkRejectedAsync(
        Guid invoiceId,
        PlatformSubscriptionInvoiceAttempt attempt,
        string? arcaResultCode,
        string? observations,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);



        return _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            await InsertAttemptAsync(attempt, cancellationToken);

            var invoice = await LoadAsync(invoiceId, cancellationToken);
            invoice.MarkRejected(
                TruncateCode(arcaResultCode),
                Truncate(observations),
                _timeProvider.GetUtcNow().UtcDateTime);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        });
    }

    public async Task MarkUnknownAsync(
        Guid invoiceId,
        string? observations,
        CancellationToken cancellationToken = default)
    {
        var invoice = await LoadAsync(invoiceId, cancellationToken);
        invoice.MarkUnknown(Truncate(observations), _timeProvider.GetUtcNow().UtcDateTime);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task AddAttemptAsync(
        PlatformSubscriptionInvoiceAttempt attempt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        await InsertAttemptAsync(attempt, cancellationToken);
    }

    private async Task InsertAttemptAsync(
        PlatformSubscriptionInvoiceAttempt attempt,
        CancellationToken cancellationToken)
    {

        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "PlatformSubscriptionInvoiceAttempts"
                ("Id", "StoreId", "InvoiceId", "AttemptKey", "AttemptedCbteNro", "Outcome",
                 "ReasonCode", "ArcaRequestXml", "ArcaResponseXml", "ConsultResponseXml",
                 "FiscalYearEnd", "RetainUntil", "LegalHold", "CreatedAt")
            VALUES
                ({attempt.Id}, {attempt.StoreId}, {attempt.InvoiceId}, {attempt.AttemptKey},
                 {attempt.AttemptedCbteNro}, {(int)attempt.Outcome}, {(int)attempt.ReasonCode},
                 {attempt.ArcaRequestXml}, {attempt.ArcaResponseXml}, {attempt.ConsultResponseXml},
                 {attempt.FiscalYearEnd}, {attempt.RetainUntil}, {attempt.LegalHold}, {attempt.CreatedAt})
            ON CONFLICT ("InvoiceId", "AttemptKey") DO NOTHING
            """,
            cancellationToken);
    }

    public async Task<DateOnly?> GetLastAuthorizedCbteFchAsync(
        Guid issuerId,
        string environment,
        int ptoVta,
        int cbteTipo,
        CancellationToken cancellationToken = default)
    {



        var authorized = (int)PlatformSubscriptionInvoiceStatus.Authorized;
        var dates = await _db.Database
            .SqlQuery<DateOnly>(
                $"""
                SELECT i."CbteFch" AS "Value"
                FROM "PlatformSubscriptionInvoices" i
                WHERE i."IssuerId" = {issuerId}
                  AND i."Environment" = {environment}
                  AND i."Status" = {authorized}
                  AND i."PtoVta" = {ptoVta}
                  AND i."CbteTipo" = {cbteTipo}
                  AND i."CbteFch" IS NOT NULL
                ORDER BY i."CbteFch" DESC
                LIMIT 1
                """)
            .ToListAsync(cancellationToken);
        return dates.Count == 0 ? null : dates[0];
    }

    private async Task<PlatformSubscriptionInvoice> LoadAsync(
        Guid invoiceId,
        CancellationToken cancellationToken) =>
        await _db.PlatformSubscriptionInvoices.SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken)
        ?? throw new InvalidOperationException($"PlatformSubscriptionInvoice {invoiceId} was not found.");

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static string? Truncate(string? value) =>
        value is null || value.Length <= ObservationsMaxLength ? value : value[..ObservationsMaxLength];

    private static string? TruncateCode(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length <= 64 ? value.Trim() : value.Trim()[..64];
}
