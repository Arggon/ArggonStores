using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Options;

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
/// Hardening (#974 follow-up / #1259): batch-sized claim lease + per-hook
/// <c>RenewLeaseAsync</c> (lease CAS) so a sequential slow-gateway sweep cannot expire the
/// tail mid-batch. Loop order: renew, then SLA, then CbteFch gate, then process.
/// </para>
/// <para>
/// SLA (#974 worker-issue-sla): ART <c>CbteFch</c> window gate via
/// <see cref="PlatformCbteFchWindow"/> (never backdate — park <c>NeedsReceptor</c> with
/// <c>OUTSIDE_CBTEFCH_WINDOW</c>) only when no invoice row exists yet (Authorized re-claim
/// must converge, not fail); T+24h Pending structured alert via one cross-tenant sweep for
/// stuck hooks (held lease or Requesting/Unknown invoice). See
/// <c>docs/runbooks/platform-invoice-issue-sla.md</c>.
/// </para>
/// </summary>
public sealed class PlatformSubscriptionInvoiceService : BackgroundService
{
    public const string PlatformClaimReason = "platform-invoice-outbox-claim";
    public const string StoreIssueReason = "platform-invoice-outbox-store";

    private static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan DefaultPeriod = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PlatformSubscriptionInvoiceService> _logger;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _period;
    private readonly TimeProvider _timeProvider;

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
            using (var optsScope = _scopeFactory.CreateScope())
            {
                var options = optsScope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
                if (!options.PlatformInvoicingEnabled)
                    return;
                batchSize = Math.Clamp(
                    options.PlatformInvoicingBatchSize <= 0 ? 25 : options.PlatformInvoicingBatchSize,
                    1,
                    200);
                slaHours = options.PlatformInvoicingIssueSlaHours <= 0
                    ? 24
                    : options.PlatformInvoicingIssueSlaHours;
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

            // renew → SLA → gate → process. Renew first so a mid-batch expiry cannot
            // drop a claimed hook before the SLA sweep and the window gate run.
            var retained = new List<PlatformSubscriptionInvoiceHookClaim>();
            if (claims.Count > 0)
            {
                _logger.LogInformation("Platform invoice outbox claimed {Count} Pending hook(s)", claims.Count);
                foreach (var claim in claims)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    try
                    {
                        using var renewScope = _scopeFactory.CreateScope();
                        var tenant = renewScope.ServiceProvider.GetRequiredService<ITenantContext>();
                        using (tenant.RunAs(claim.StoreId, StoreIssueReason))
                        {
                            var outbox = renewScope.ServiceProvider
                                .GetRequiredService<IPlatformSubscriptionInvoiceOutbox>();
                            // M1: renew is a lease CAS — 0 rows means another worker stole the hook
                            // after expiry; abort without ProcessAsync / MarkIssued / MarkFailed.
                            if (!await outbox.RenewLeaseAsync(
                                    claim.HookId, claim.LeaseUntilUtc, stoppingToken))
                            {
                                _logger.LogWarning(
                                    "Platform invoice outbox hook {HookId} lost claim lease on renew; aborting",
                                    claim.HookId);
                                continue;
                            }

                            retained.Add(claim);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
                    {
                        _logger.LogError(ex, "Platform invoice outbox failed for hook {HookId}", claim.HookId);
                    }
                }
            }

            // Cross-tenant SLA: stuck Pending (held lease or Requesting/Unknown invoice).
            // Runs even when this sweep claimed nothing so Requesting/Unknown backlog alerts.
            using (var slaScope = _scopeFactory.CreateScope())
            {
                var options = slaScope.ServiceProvider.GetRequiredService<IOptions<BillingOptions>>().Value;
                if (!options.PlatformInvoicingEnabled)
                    return;

                var tenant = slaScope.ServiceProvider.GetRequiredService<ITenantContext>();
                using (tenant.RunAsPlatform(PlatformClaimReason))
                {
                    var outbox = slaScope.ServiceProvider
                        .GetRequiredService<IPlatformSubscriptionInvoiceOutbox>();
                    var breaches = await outbox.ListPendingSlaBreachesAsync(
                        TimeSpan.FromHours(slaHours),
                        stoppingToken);
                    foreach (var breach in breaches)
                    {
                        var ageHours = (int)(_timeProvider.GetUtcNow().UtcDateTime - breach.CreatedAtUtc).TotalHours;
                        _logger.LogWarning(
                            "PlatformInvoiceSlaBreach: hook {HookId} store {StoreId} ageHours {AgeHours} slaHours {SlaHours} — still Pending; see docs/runbooks/platform-invoice-issue-sla.md",
                            breach.HookId,
                            breach.StoreId,
                            ageHours,
                            slaHours);
                    }
                }
            }

            if (retained.Count == 0)
                return;

            var now = _timeProvider.GetUtcNow().UtcDateTime;
            foreach (var claim in retained)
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
                        var store = storeScope.ServiceProvider
                            .GetRequiredService<IPlatformSubscriptionInvoiceStore>();

                        // Never backdate CbteFch: gate only when no invoice row exists yet.
                        // Reuses #1266 PlatformCbteFchWindow (ART date, official ±10 service window).
                        // Authorized re-claim (crash before MarkIssued) must converge via ProcessAsync
                        // even outside the window — never park a CAE'd invoice.
                        var existing = await store.FindByHookIdAsync(claim.HookId, stoppingToken);
                        if (existing is null)
                        {
                            if (!PlatformCbteFchWindow.IsWithin(
                                    PlatformFacturaCMoney.ConceptoServicios, claim.CreatedAtUtc, now))
                            {
                                var cbteFch = PlatformCbteFchWindow.ToIssueDate(claim.CreatedAtUtc);
                                _logger.LogError(
                                    "PlatformInvoiceOutsideCbteFchWindow: hook {HookId} store {StoreId} cbteFch {CbteFch} windowDays {WindowDays} — auto-issue blocked; ops runbook docs/runbooks/platform-invoice-issue-sla.md",
                                    claim.HookId,
                                    claim.StoreId,
                                    cbteFch,
                                    PlatformCbteFchWindow.ServiceWindowDays);
                                await outbox.MarkNeedsReceptorAsync(
                                    claim.HookId,
                                    PlatformCbteFchWindow.ErrorOutsideCbteFchWindow,
                                    stoppingToken);
                                continue;
                            }
                        }

                        var processor = storeScope.ServiceProvider
                            .GetRequiredService<IPlatformSubscriptionInvoiceProcessor>();
                        var outcome = await processor.ProcessAsync(claim, stoppingToken);
                        if (outcome is not (PlatformInvoicingProcessOutcome.Ignored
                            or PlatformInvoicingProcessOutcome.PendingManual
                            or PlatformInvoicingProcessOutcome.ParkedForReview))
                        {
                            _logger.LogInformation(
                                "Platform invoice outbox hook {HookId} => {Outcome}",
                                claim.HookId,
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
