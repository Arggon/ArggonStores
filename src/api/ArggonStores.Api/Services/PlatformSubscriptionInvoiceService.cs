using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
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
/// SLA (#974 worker-issue-sla): ART <c>CbteFch</c> window gate (never backdate — park with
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
            int windowDays;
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
                windowDays = options.PlatformInvoicingCbteFchServiceWindowDays < 0
                    ? PlatformFacturaCBusinessDate.DefaultServiceWindowDays
                    : options.PlatformInvoicingCbteFchServiceWindowDays;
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

                    // Cross-tenant SLA: stuck Pending (held lease or Requesting/Unknown invoice).
                    // Runs even when this sweep claimed nothing so Requesting/Unknown backlog alerts.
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

            if (claims.Count == 0)
                return;

            _logger.LogInformation("Platform invoice outbox claimed {Count} Pending hook(s)", claims.Count);

            var now = _timeProvider.GetUtcNow().UtcDateTime;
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
                        var store = storeScope.ServiceProvider
                            .GetRequiredService<IPlatformSubscriptionInvoiceStore>();

                        // Never backdate CbteFch: gate only when no invoice row exists yet.
                        // Authorized re-claim (crash before MarkIssued) must converge via ProcessAsync
                        // even outside the window — failing would park a CAE'd invoice as Failed.
                        var existing = await store.FindByHookIdAsync(claim.HookId, stoppingToken);
                        if (existing is null)
                        {
                            var cbteFch = PlatformFacturaCBusinessDate.ToArtDate(claim.CreatedAtUtc);
                            if (!PlatformFacturaCBusinessDate.IsWithinServiceWindow(cbteFch, now, windowDays))
                            {
                                _logger.LogError(
                                    "PlatformInvoiceOutsideCbteFchWindow: hook {HookId} store {StoreId} cbteFch {CbteFch} windowDays {WindowDays} — auto-issue blocked; ops runbook docs/runbooks/platform-invoice-issue-sla.md",
                                    claim.HookId,
                                    claim.StoreId,
                                    cbteFch,
                                    windowDays);
                                await outbox.MarkFailedAsync(
                                    claim.HookId,
                                    PlatformSubscriptionInvoiceProcessor.ErrorOutsideCbteFchWindow,
                                    stoppingToken);
                                continue;
                            }
                        }

                        var processor = storeScope.ServiceProvider
                            .GetRequiredService<IPlatformSubscriptionInvoiceProcessor>();
                        var outcome = await processor.ProcessAsync(claim, stoppingToken);
                        if (outcome is not (PlatformInvoicingProcessOutcome.Ignored
                            or PlatformInvoicingProcessOutcome.PendingManual))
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
