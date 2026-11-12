using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Application.Billing;

/// <summary>
/// Feature flag and gap clocks for seller subscriptions (#973). Default off = registration
/// and access behave as today.
/// Trial path (<c>PARAM_END_OF_TRIAL_POLICY</c>): GraceDays/SuspendDays/Retention = 7/14/90.
/// Paying PastDue (<c>PARAM_FAILED_PAYMENT_POLICY</c>, Option B / #1032): unshared clocks
/// GraceDays=10 (soft messaging), ReadOnlyFromDay=15, SuspendFromDay=30, Retention=90.
/// Retention on both paths is <b>90 days after suspension</b> (<c>SuspendedSince</c>), per
/// Gonzalo's policy via Agent Lead, design-972 §7.5 / Legal D5 — not from GraceStartedAt.
/// Band moves (#973 Slice 5): <c>PARAM_BAND_UPGRADE_NOTICE_DAYS</c> ≥15 (default 15),
/// <c>PARAM_BAND_DOWNGRADE_CYCLES</c> = 2, <c>PARAM_GMV_WINDOW_DAYS</c> = 90.
/// </summary>
public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>When false, skip trial create on register and do not gate on subscription.</summary>
    public bool SubscriptionsEnabled { get; set; }

    /// <summary>
    /// When false (default), hide baja/arrepentimiento entry points and return 404 from
    /// those POSTs. Stays off in production until #973 handles cancel and withdrawal end to
    /// end (#745 A / Legal). Independent of <see cref="SubscriptionsEnabled"/> so trials can
    /// ship without stub buttons.
    /// </summary>
    public bool SelfServiceCancelEnabled { get; set; }

    /// <summary>
    /// When false (default), art. 10 ter constancia email delivery stays no-op
    /// (B2 — no production sender yet; see <c>ConstanciaArt10TerEmailGate</c>).
    /// Independent of <see cref="AcuseEmailDeliveryEnabled"/> so the 24h acuse can
    /// ship with ACS while constancia email stays blocked by #1184 / counsel (#1204).
    /// </summary>
    public bool ConstanciaEmailDeliveryEnabled { get; set; }

    /// <summary>
    /// When false (default), cancel acuse email stays no-op.
    /// When true, <c>EmailConstanciaDelivery</c> sends the Disp. 954 art. 5 acuse
    /// (código de trámite) via <c>IEmailSender</c> within the cancel request, and
    /// <c>EmailAcuseReconcileTracker</c> / <c>EmailAcuseReconcileService</c> run the
    /// 24h Unknown probe + Failed retry. Independent of
    /// <see cref="ConstanciaEmailDeliveryEnabled"/> and
    /// <see cref="SelfServiceCancelEnabled"/> so CI can test acuse delivery without
    /// enabling the public buttons or the art. 10 ter constancia email (#1206).
    /// Prod enablement needs ACS + the #1204 checklist (see transactional-email runbook).
    /// </summary>
    public bool AcuseEmailDeliveryEnabled { get; set; }

    /// <summary>
    /// When false (default), Mi suscripción hides constancia list/download and the
    /// read APIs return 404. When true, a store can see and download its own
    /// tenant-scoped constancias (read-only). Recording a Delivered delivery row
    /// with Channel=<c>Mi suscripción</c> clears the 72h overdue sweep without
    /// sending email. Independent of <see cref="ConstanciaEmailDeliveryEnabled"/>
    /// (email path stays blocked by #1184 / counsel). Prod stays off until Legal
    /// re-check (#1207).
    /// <para>
    /// <b>Sticky:</b> once this flag is turned on in an environment, it must never
    /// be turned off again (see <c>docs/runbooks/constancia-mi-suscripcion.md</c>).
    /// Turning it off would leave Delivered Mi suscripción rows while the view is
    /// unavailable.
    /// </para>
    /// </summary>
    public bool ConstanciaViewEnabled { get; set; }

    /// <summary>
    /// When false (default), the #1210 automatic Mercado Pago refund worker is a no-op.
    /// When true, <c>ArrepentimientoRefundTracker</c> settles <c>RefundPending</c> charges via
    /// platform MP refunds, records the attempt, and appends a decided constancia version.
    /// Independent of <see cref="SelfServiceCancelEnabled"/> so CI can exercise the path
    /// without enabling the public buttons. Stays off in production until Legal B3 PASS
    /// and sandbox evidence (#1210). Requires <see cref="ConstanciaViewEnabled"/> when on
    /// (startup validate — decided constancia must have a delivery channel).
    /// </summary>
    public bool ArrepentimientoAutoRefundEnabled { get; set; }

    /// <summary>
    /// Hours after an arrepentimiento refund attempt is created before it is treated as overdue
    /// for alerting (#1210). Default 72 (same SLA class as art. 10 ter delivery).
    /// </summary>
    public int ArrepentimientoRefundDeadlineHours { get; set; } = 72;

    /// <summary>
    /// Max MP Failed outcomes for one attempt before the worker stops retrying and emits an ops alert
    /// (Finance N2). Default 12 (~1h of 5-min sweeps). Overdue alert still covers Failed.
    /// </summary>
    public int ArrepentimientoRefundMaxFailures { get; set; } = 12;

    /// <summary>
    /// Hours an attempt may stay Unknown because in-flight MP refunds
    /// (pending / in_process / authorized) cover the charge before the tracker
    /// emits an ops alert (same path as the #1218 retry cap). Default 168 (7 days),
    /// measured from <c>RequestedAt</c> when set, otherwise <c>CreatedAt</c>.
    /// The charge stays RefundPending and later sweeps keep re-listing. Code default
    /// only — not set in prod, ADO, or Azure config.
    /// </summary>
    public int ArrepentimientoRefundInFlightUnknownHours { get; set; } = 168;

    /// <summary>
    /// Second latch for live (non-sandbox) MP refunds (#1220 / Security P2). Default false.
    /// Even with <see cref="ArrepentimientoAutoRefundEnabled"/> on, production refunds require this
    /// true <b>or</b> <c>PlatformMercadoPago:UseSandbox=true</c>. Stays off until sandbox E2E + Legal PASS.
    /// </summary>
    public bool ArrepentimientoLiveRefundsEnabled { get; set; }

    /// <summary>
    /// Public web origin for deep links in acuse email (e.g. https://app.example.com).
    /// When empty, Mi suscripción links use a root-relative path only.
    /// </summary>
    public string? PublicAppBaseUrl { get; set; }

    /// <summary>End-of-trial full-access window (UTC inclusive threshold). Trial only.</summary>
    public int GraceDays { get; set; } = 7;

    /// <summary>End-of-trial Suspended threshold (days from GraceStartedAt). Trial only.</summary>
    public int SuspendDays { get; set; } = 14;

    /// <summary>
    /// Operational retention after suspension (trial path). Default 90 days from
    /// <c>SuspendedSince</c> (design-972 §7.5 / Legal D5 / Gonzalo policy via Agent Lead).
    /// </summary>
    public int RetentionDaysAfterSuspend { get; set; } = 90;

    /// <summary>
    /// PastDue soft/MP-retry messaging window (Option B). Does <b>not</b> force ReadOnly;
    /// access stays full until <see cref="PastDueReadOnlyFromDay"/>.
    /// </summary>
    public int PastDueGraceDays { get; set; } = 10;

    /// <summary>PastDue → ReadOnly when now &gt;= GraceStartedAt + this many days (Option B = 15).</summary>
    public int PastDueReadOnlyFromDay { get; set; } = 15;

    /// <summary>PastDue → Suspended when now &gt;= GraceStartedAt + this many days (Option B = 30).</summary>
    public int PastDueSuspendFromDay { get; set; } = 30;

    /// <summary>
    /// PastDue retention days <b>after suspension</b> (<c>SuspendedSince</c>), not after
    /// grace start (Option B = 90; same policy as trial — design-972 §7.5 / Legal D5 /
    /// Gonzalo via Agent Lead).
    /// </summary>
    public int PastDueRetentionDays { get; set; } = 90;

    /// <summary>
    /// Days before <c>TrialEndsAt</c> to emit reminder stubs (<c>PARAM_TRIAL_REMINDER_DAYS</c>).
    /// Real email is #1005; Slice 4 only appends audit events.
    /// </summary>
    public int[] TrialReminderDaysBeforeEnd { get; set; } = [14, 7, 1];

    /// <summary>
    /// Platform sweep page size for <c>ListStoreIdsForLifecycleSweepAsync</c> (Billing:GapJobBatchSize).
    /// Keyset pages ordered by StoreId; default 500.
    /// </summary>
    public int GapJobBatchSize { get; set; } = 500;

    /// <summary>
    /// Days of notice before a higher-band fee applies (<c>PARAM_BAND_UPGRADE_NOTICE_DAYS</c>).
    /// Gonzalo floor ≥15; default 15 (planes UI #1020). Use 30 when the billing calendar allows.
    /// </summary>
    public int BandUpgradeNoticeDays { get; set; } = 15;

    /// <summary>
    /// Consecutive monthly billing cycles at/below the lower band before downgrade
    /// (<c>PARAM_BAND_DOWNGRADE_CYCLES</c>). Approved value = 2.
    /// </summary>
    public int BandDowngradeCycles { get; set; } = 2;

    /// <summary>
    /// Trailing calendar days for GMV_90 smoothing (<c>PARAM_GMV_WINDOW_DAYS</c>). Default 90.
    /// </summary>
    public int GmvWindowDays { get; set; } = 90;

    /// <summary>
    /// Platform sweep page size for the daily band job (Billing:BandJobBatchSize). Default 500.
    /// </summary>
    public int BandJobBatchSize { get; set; } = 500;

    /// <summary>
    /// Max UpdatePreapprovalAmountAsync attempts per store per band sweep when reconciling a
    /// committed plan amount that drifted from MP (Billing:BandAmountReconcileMaxAttempts). Default 2.
    /// </summary>
    public int BandAmountReconcileMaxAttempts { get; set; } = 2;

    /// <summary>
    /// When false (default), the #974 platform subscription invoice worker is a no-op:
    /// no hook is claimed and no Factura C is issued. Registration stays inert until the
    /// platform fiscal issuer seed, the ARCA adapter (#2d) and the contador sign-off land.
    /// Independent of <see cref="SubscriptionsEnabled"/> so hooks can accrue (offline
    /// phase-1) without the worker draining them before the fiscal path is approved.
    /// </summary>
    public bool PlatformInvoicingEnabled { get; set; }

    /// <summary>
    /// ARCA environment whose active <c>PlatformFiscalIssuer</c> the worker resolves
    /// (Billing:PlatformInvoicingEnvironment). Default Homologacion; production enablement
    /// is an ops/Gonzalo decision (design-974 §8.1).
    /// </summary>
    public PlatformFiscalEnvironment PlatformInvoicingEnvironment { get; set; } =
        PlatformFiscalEnvironment.Homologacion;

    /// <summary>
    /// Max hooks claimed per worker sweep (Billing:PlatformInvoicingBatchSize). Default 25.
    /// </summary>
    public int PlatformInvoicingBatchSize { get; set; } = 25;

    /// <summary>
    /// Claim lease, in seconds, written on hook rows while Pending (Billing:PlatformInvoicingLeaseSeconds).
    /// A crashed worker's hook is re-claimable after this window; default 300 (5 min).
    /// </summary>
    public int PlatformInvoicingLeaseSeconds { get; set; } = 300;

    /// <summary>
    /// Bound on each gateway call made by the worker (Billing:PlatformInvoicingGatewayTimeoutSeconds).
    /// Access/charge never waits on this path; the timeout only decides Unknown vs Pending retry.
    /// Default 30s.
    /// </summary>
    public int PlatformInvoicingGatewayTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Base URL for the RG 4892 QR persisted on authorized invoices
    /// (Billing:PlatformInvoicingQrBaseUrl). Null keeps the builder's
    /// <c>https://www.arca.gob.ar/fe/qr/</c> default (design-974 §6).
    /// </summary>
    public string? PlatformInvoicingQrBaseUrl { get; set; }

    /// <summary>
    /// Target issue window in hours from hook <c>CreatedAt</c> (Billing:PlatformInvoicingIssueSlaHours).
    /// Hooks still Pending past this age emit a structured SLA alert (DLQ path). Default 24.
    /// Valid range 1..168; out-of-range values fail startup validation (no silent fallback).
    /// </summary>
    public int PlatformInvoicingIssueSlaHours { get; set; } = 24;

    /// <summary>
    /// When false (default), the #1266 PlatformAdmin parked-hook ops surface is hidden
    /// (<c>GET/POST /api/platform-admin/billing/invoice-hooks/*</c> return 404):
    /// no cross-tenant parked-hook list and no re-date/close resolution. Default off like every
    /// other PlatformAdmin/billing flag. Enabling it does <b>not</b> issue anything: re-dated hooks
    /// still wait for the flag-gated worker (<see cref="PlatformInvoicingEnabled"/>), and no
    /// hand-typed CAE exists on the surface.
    /// </summary>
    public bool PlatformInvoiceOpsEnabled { get; set; }

    /// <summary>
    /// When false (default), the #974 monotributo tripwire daily job is a no-op.
    /// When true, evaluates rolling/annualized Factura C − NC C on two independent tracks
    /// (recategorization A + regime-exit K) and writes alert + audit only.
    /// </summary>
    public bool MonotributoTripwireEnabled { get; set; }

    /// <summary>
    /// Recategorization-track cap ARS (Billing:MonotributoCapArs). Configurable; default
    /// categoría A = 12.009.410,45 (Finance 2026-11-09). No auto-scrape.
    /// </summary>
    public decimal MonotributoCapArs { get; set; } = MonotributoDefaults.RecategorizationCapArs;

    /// <summary>Recategorization-track label. Default <c>A 2026-08</c>.</summary>
    public string MonotributoCapLabel { get; set; } = MonotributoDefaults.RecategorizationCapLabel;

    /// <summary>
    /// Regime-exit-track cap ARS (Billing:MonotributoExitCapArs). Configurable; default
    /// categoría K = 126.610.838,75. Set ≤ 0 to disable the exit track.
    /// </summary>
    public decimal MonotributoExitCapArs { get; set; } = MonotributoDefaults.RegimeExitCapArs;

    /// <summary>Regime-exit-track label. Default <c>K 2026-08</c>.</summary>
    public string MonotributoExitCapLabel { get; set; } = MonotributoDefaults.RegimeExitCapLabel;

    /// <summary>Watch threshold as a fraction of each track cap (default 0.70).</summary>
    public decimal MonotributoWatchRatio { get; set; } = MonotributoDefaults.WatchRatio;

    /// <summary>Urgent threshold as a fraction of each track cap (default 0.85).</summary>
    public decimal MonotributoUrgentRatio { get; set; } = MonotributoDefaults.UrgentRatio;

    /// <summary>
    /// When true (default), emit soft FYI when paying MRR×12 trips the same thresholds.
    /// Labeled <b>projection</b> — never the compliance figure.
    /// </summary>
    public bool MonotributoTripwireProjectionEnabled { get; set; } = true;

    /// <summary>
    /// Goods-only unit-price max (Billing:MonotributoUnitPriceMaxArs). Default 716.840,77.
    /// SaaS services are N/A — see <see cref="MonotributoUnitPriceCheckEnabled"/>.
    /// </summary>
    public decimal MonotributoUnitPriceMaxArs { get; set; } = 716_840.77m;

    /// <summary>
    /// When false (default), the unit-price hook is inert. Even when true, services resolve to
    /// N/A and never block issuance.
    /// </summary>
    public bool MonotributoUnitPriceCheckEnabled { get; set; }

    /// <summary>
    /// Monotributo issuer CUIT (Billing:MonotributoIssuerCuit). Rolling sums include
    /// Production invoices/NCs whose IssuerId matches a Production PlatformFiscalIssuer
    /// with this CUIT (active or not; homologación and other CUITs excluded). Dashes
    /// and spaces are stripped (<see cref="ArggonStores.Domain.ValueObjects.Cuit.Normalize"/>);
    /// the value must then be exactly 11 digits. When empty, whitespace, or not 11
    /// digits and the tripwire is on, the sweep fail-closes (no total, Error log +
    /// skipped metric) and does not fail API startup.
    /// </summary>
    public string MonotributoIssuerCuit { get; set; } = string.Empty;
}
