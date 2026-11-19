using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Invoicing.Ops;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Options;
using System.Diagnostics.Metrics;

namespace ArggonStores.Api.Services;

/// <summary>
/// #974 Slice 2b platform subscription invoice outbox worker (BackgroundService, not Hangfire).
/// Gated by <see cref="BillingOptions.PlatformInvoicingEnabled"/> (default false).
/// <para>
/// Runs the cross-tenant claim under <c>RunAsPlatform</c>; issuance for each claimed hook runs
/// in its own scope under <c>RunAs(storeId)</c>. The worker is fully independent from the
/// charge/access path: <c>ApplySubscriptionPayment</c> only appends the Pending hook and never
/// waits on ARCA (design-974 §3), so a slow or failing gateway cannot block access.
/// </para>
/// <para>
/// Hardening (#974 follow-up / #1259 / #1260): batch-sized claim lease + per-hook
/// <c>RenewLeaseAsync</c> immediately before the CbteFch gate and <c>ProcessAsync</c>
/// (lease CAS, never shortens). The SLA sweep runs once per tick, separately from the
/// per-hook loop, and a failure there never skips processing.
/// </para>
/// <para>
/// SLA (#974 worker-issue-sla): ART <c>CbteFch</c> window gate via
/// <see cref="PlatformCbteFchWindow"/> (never backdate — park <c>NeedsReceptor</c> with
/// <c>OUTSIDE_CBTEFCH_WINDOW</c>) only when no invoice row exists yet (Authorized re-claim
/// must converge, not fail); T+24h Pending structured alert via one cross-tenant sweep for
/// stuck hooks (held lease or Requesting/Unknown invoice), excluding hooks this worker
/// currently holds. See <c>docs/runbooks/platform-invoice-issue-sla.md</c>.
/// </para>
/// <para>
/// Ops visibility (#1266 <c>task-1266-needsreceptor-out-of-window-ops</c>): once per tick the
/// same flag gate emits the parked <c>NeedsReceptor</c> gauges and one structured
/// <c>PlatformInvoiceNeedsReceptorParked</c> warning for ops-owned parks (never log-only: the
/// bounded PlatformAdmin list/runbook is the product path). Audited ops re-dates feed
/// <see cref="PlatformSubscriptionInvoiceHookClaim.InvoiceDateOverride"/> into the window gate
/// below; issuance itself remains behind <c>Billing:PlatformInvoicingEnabled</c>.
/// </para>
/// </summary>
public sealed class PlatformSubscriptionInvoiceService : BackgroundService
{
    public const string PlatformClaimReason = "platform-invoice-outbox-claim";
    public const string StoreIssueReason = "platform-invoice-outbox-store";

    /// <summary>Allowlisted <c>RunAsPlatform</c> reason for the parked-hook gauges/alert read.</summary>
    public const string PlatformParkedHooksReadReason = "platform-invoice-outbox-parked-hooks-read";

    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromMinutes(1);

    private static readonly Meter OpsMeter = new(PlatformInvoiceOpsMeters.Name, "1.0.0");
    private static readonly Gauge<long> ParkedGauge =
        OpsMeter.CreateGauge<long>(PlatformInvoiceOpsMeters.ParkedGauge);
    private static readonly Gauge<long> OldestParkedAgeHoursGauge =
        OpsMeter.CreateGauge<long>(PlatformInvoiceOpsMeters.OldestParkedAgeHoursGauge);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PlatformSubscriptionInvoiceService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;
    private readonly HashSet<Guid> _loggedSlaBreachHookIds = new();
    /// <summary>Last non-data parked count an ops warning was emitted for (alert de-duplication).</summary>
    private int? _lastWarnedNonDataParkedCount;

    public PlatformSubscriptionInvoiceService(
        IServiceScopeFactory scopeFactory,
        ILogger<PlatformSubscriptionInvoiceService> logger,
        TimeSpan? initialDelay = null,
        TimeSpan? period = null,
        TimeProvider? timeProvider = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _initialDelay = initialDelay ?? DefaultInitialDelay;
        _period = period ?? DefaultPeriod;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation("Platform subscription invoice service started (period: {Period})", _period);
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
            _logger.LogDebug(ex, "Platform subscription invoice service stopped");
        }
    }

    /// <summary>One sweep cycle (also used by tests).</summary>
    internal async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            int batchSize;
            int slaHours;
            DateTime now;
            using (var optsScope = _scopeFactory.CreateScope())
            {
                var options = optsScope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
                if (!options.PlatformInvoicingEnabled)
                    return;
                batchSize = Math.Clamp(
                    options.PlatformInvoicingBatchSize <= 0 ? 25 : options.PlatformInvoicingBatchSize,
                    1,
                    200);
                slaHours = options.PlatformInvoicingIssueSlaHours;
                now = _timeProvider.GetUtcNow().UtcDateTime;
            }

            IReadOnlyList<PlatformSubscriptionInvoiceHookClaim> claims;
            using (var claimScope = _scopeFactory.CreateScope())
            {
                var options = claimScope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
                if (!options.PlatformInvoicingEnabled)
                    return;

                var tenant = claimScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAsPlatform(PlatformClaimReason))
                {
                    var outbox = claimScope.ServiceProvider
                        .GetRequiredService<IPlatformSubscriptionInvoiceOutbox>();
                    claims = await outbox.ClaimPendingAsync(batchSize, stoppingToken);
                }
            }

            if (claims.Count > 0)
            {
                _logger.LogInformation("Platform invoice outbox claimed {Count} Pending hook(s)", claims.Count);
            }

            // SLA once per tick, isolated from the per-hook loop so a query failure never
            // skips processing. Uses the sweep's single `now`.
            try
            {
                using var slaScope = _scopeFactory.CreateScope();
                var options = slaScope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
                if (options.PlatformInvoicingEnabled)
                {
                    var tenant = slaScope.ServiceProvider.GetRequiredService<ITenantContext>();
                    using (tenant.RunAsPlatform(PlatformClaimReason))
                    {
                        var outbox = slaScope.ServiceProvider
                            .GetRequiredService<IPlatformSubscriptionInvoiceOutbox>();
                        var breaches = await outbox.ListPendingSlaBreachesAsync(
                            TimeSpan.FromHours(slaHours),
                            now,
                            stoppingToken);
                        if (breaches.Count >= IPlatformSubscriptionInvoiceOutbox.SlaBreachLimit)
                        {
                            _logger.LogWarning(
                                "PlatformInvoiceSlaBreach cap hit: listed {Count} Pending breaches (limit {Limit}); older hooks may be invisible this tick",
                                breaches.Count,
                                IPlatformSubscriptionInvoiceOutbox.SlaBreachLimit);
                        }

                        var heldByThisWorker = claims.Select(c => c.HookId).ToHashSet();
                        foreach (var breach in breaches)
                        {
                            if (heldByThisWorker.Contains(breach.HookId))
                                continue;
                            if (!_loggedSlaBreachHookIds.Add(breach.HookId))
                                continue;

                            var ageHours = (int)(now - breach.CreatedAtUtc).TotalHours;
                            _logger.LogWarning(
                                "PlatformInvoiceSlaBreach: hook {HookId} store {StoreId} ageHours {AgeHours} slaHours {SlaHours} — still Pending; see docs/runbooks/platform-invoice-issue-sla.md",
                                breach.HookId,
                                breach.StoreId,
                                ageHours,
                                slaHours);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
            {
                _logger.LogError(ex, "Platform invoice outbox SLA sweep failed");
            }

            // #1266 ops visibility once per tick: parked NeedsReceptor gauges + a structured
            // warning for ops-owned parks (data parks are the store's own fixable case).
            // Isolated from issuance; a failure here never skips the per-hook loop.
            try
            {
                using var opsScope = _scopeFactory.CreateScope();
                var opsOptions = opsScope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
                if (opsOptions.PlatformInvoicingEnabled)
                {
                    var tenant = opsScope.ServiceProvider.GetRequiredService<ITenantContext>();
                    using (tenant.RunAsPlatform(PlatformParkedHooksReadReason))
                    {
                        var opsRepo = opsScope.ServiceProvider
                            .GetRequiredService<IPlatformInvoiceOpsRepository>();
                        var summary = await opsRepo.GetParkedSummaryAsync(stoppingToken);
                        var dataCount = summary.CountsByCode
                            .Where(c => PlatformInvoiceParkCodes.IsDataPark(c.ErrorCode))
                            .Sum(c => c.Count);
                        var nonDataCount = summary.TotalParked - dataCount;
                        var oldestAgeHours = summary.OldestCreatedAtUtc is { } oldest
                            ? (long)Math.Max(0, (now - oldest).TotalHours)
                            : 0L;

                        ParkedGauge.Record(
                            nonDataCount,
                            new KeyValuePair<string, object?>("park_class", PlatformInvoiceParkCodes.OpsKind));
                        ParkedGauge.Record(
                            dataCount,
                            new KeyValuePair<string, object?>("park_class", PlatformInvoiceParkCodes.DataKind));
                        OldestParkedAgeHoursGauge.Record(oldestAgeHours);

                        if (nonDataCount > 0 && _lastWarnedNonDataParkedCount != nonDataCount)
                        {
                            _lastWarnedNonDataParkedCount = nonDataCount;
                            _logger.LogWarning(
                                "PlatformInvoiceNeedsReceptorParked: nonData {NonDataCount} data {DataCount} oldestAgeHours {OldestAgeHours} — ops list GET /api/platform-admin/billing/invoice-hooks/needs-receptor; see docs/runbooks/platform-invoice-parked-hooks.md",
                                nonDataCount,
                                dataCount,
                                oldestAgeHours);
                        }
                        else if (nonDataCount == 0)
                        {
                            _lastWarnedNonDataParkedCount = null;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
            {
                _logger.LogError(ex, "Platform invoice parked-hook ops metric sweep failed");
            }

            foreach (var claim in claims)
            {
                stoppingToken.ThrowIfCancellationRequested();
                try
                {
                    using var storeScope = _scopeFactory.CreateScope();
                    var tenant = storeScope.ServiceProvider.GetRequiredService<ITenantContext>();
                    using (tenant.RunAs(claim.StoreId, StoreIssueReason))
                    {
                        var outbox = storeScope.ServiceProvider
                            .GetRequiredService<IPlatformSubscriptionInvoiceOutbox>();

                        // Renew immediately before the gate and ProcessAsync. 0 rows (null)
                        // means another worker stole the hook after expiry; abort this hook.
                        var renewedLeaseUntil = await outbox.RenewLeaseAsync(
                            claim.HookId, claim.LeaseUntilUtc, stoppingToken);
                        if (renewedLeaseUntil is null)
                        {
                            _logger.LogWarning(
                                "Platform invoice outbox hook {HookId} lost claim lease on renew; aborting",
                                claim.HookId);
                            continue;
                        }

                        var owned = claim with { LeaseUntilUtc = renewedLeaseUntil.Value };
                        var store = storeScope.ServiceProvider
                            .GetRequiredService<IPlatformSubscriptionInvoiceStore>();

                        // Never backdate CbteFch: gate only when no invoice row exists yet.
                        // Reuses #1266 PlatformCbteFchWindow (ART date, official ±10 service window).
                        // An audited ops re-date (InvoiceDateOverride) is the basis when set; the
                        // processor re-applies the same window + 10016 rule independently.
                        // Authorized re-claim (crash before MarkIssued) must converge via ProcessAsync
                        // even outside the window — never park a CAE'd invoice.
                        var existing = await store.FindByHookIdAsync(owned.HookId, stoppingToken);
                        if (existing is null)
                        {
                            var basisDate = owned.InvoiceDateOverride
                                ?? PlatformCbteFchWindow.ToIssueDate(owned.CreatedAtUtc);
                            if (!PlatformCbteFchWindow.IsWithin(
                                    PlatformFacturaCMoney.ConceptoServicios, basisDate, now))
                            {
                                var cbteFch = basisDate;
                                _logger.LogError(
                                    "PlatformInvoiceOutsideCbteFchWindow: hook {HookId} store {StoreId} cbteFch {CbteFch} windowDays {WindowDays} — auto-issue blocked; ops runbook docs/runbooks/platform-invoice-parked-hooks.md",
                                    owned.HookId,
                                    owned.StoreId,
                                    cbteFch,
                                    PlatformCbteFchWindow.ServiceWindowDays);
                                await outbox.MarkNeedsReceptorAsync(
                                    owned.HookId,
                                    owned.StoreId,
                                    PlatformCbteFchWindow.ErrorOutsideCbteFchWindow,
                                    owned.LeaseUntilUtc,
                                    stoppingToken);
                                continue;
                            }
                        }

                        var processor = storeScope.ServiceProvider
                            .GetRequiredService<IPlatformSubscriptionInvoiceProcessor>();
                        var outcome = await processor.ProcessAsync(owned, stoppingToken);
                        if (outcome is not (PlatformInvoicingProcessOutcome.Ignored
                            or PlatformInvoicingProcessOutcome.PendingManual
                            or PlatformInvoicingProcessOutcome.ParkedForReview))
                        {
                            _logger.LogInformation(
                                "Platform invoice outbox hook {HookId} => {Outcome}",
                                owned.HookId,
                                outcome);
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
                {
                    // One bad hook must not stop the batch; its lease expires and it is retried.
                    _logger.LogError(ex, "Platform invoice outbox failed for hook {HookId}", claim.HookId);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogError(ex, "Platform invoice outbox sweep failed");
        }
    }
}
