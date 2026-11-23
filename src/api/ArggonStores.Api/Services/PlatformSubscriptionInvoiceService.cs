using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Invoicing.Ops;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Options;
using System.Diagnostics.Metrics;

namespace ArggonStores.Api.Services;

































public sealed class PlatformSubscriptionInvoiceService : BackgroundService
{
    public const string PlatformClaimReason = "platform-invoice-outbox-claim";
    public const string StoreIssueReason = "platform-invoice-outbox-store";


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
