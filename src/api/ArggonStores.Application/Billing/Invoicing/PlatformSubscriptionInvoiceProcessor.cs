using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Fiscal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// #974 Slice 2b worker handler.
/// <para>
/// Manual mode (<see cref="PlatformIssuingMode.ManualComprobantesEnLinea"/>): create the
/// <c>PendingManual</c> invoice from the claimed hook and stop — no gateway call; ops issues in
/// Comprobantes en línea and the admin record-CAE path marks the invoice Authorized / hook Issued.
/// </para>
/// <para>
/// Automated mode (<see cref="PlatformIssuingMode.AutomatedRece"/>): allocate the ARCA number,
/// persist <c>Requesting</c> before the call (design-974 §5.1 step 4), then drive the
/// <see cref="IPlatformSubscriptionInvoicingGateway"/> adapter (fakes until #2d lands). Timeouts
/// are bounded so a slow ARCA never becomes an unbounded worker stall; the charge/access path
/// never calls this code (design-974 §3).
/// </para>
/// <para>
/// <b>Security P3 / threat P5:</b> <see cref="PlatformCaeRequest.ImpTotal"/> and every amount in
/// the invoice come from the claimed hook row only. This handler intentionally has no
/// client/request DTO on its input surface.
/// </para>
/// </summary>
public sealed class PlatformSubscriptionInvoiceProcessor : IPlatformSubscriptionInvoiceProcessor
{
    /// <summary>Controlled hook error codes (persisted in <c>SubscriptionInvoiceHooks.LastErrorCode</c>).</summary>
    public const string ErrorIssuerNotConfigured = "ISSUER_NOT_CONFIGURED";
    public const string ErrorReceiverCuitMissing = "RECEIVER_CUIT_MISSING";
    public const string ErrorChargeNotFound = "CHARGE_NOT_FOUND";
    public const string ErrorAmountInvalid = "AMOUNT_INVALID";
    public const string ErrorArcaRejected = "ARCA_REJECTED";
    public const string ErrorArcaUnknown = "ARCA_UNKNOWN";
    public const string ErrorArcaUnparseable = "ARCA_UNPARSEABLE";
    public const string ErrorGatewayNotConfigured = "GATEWAY_NOT_CONFIGURED";

    private const int FiscalArchiveYears = 10;
    private const long FirstCbteNro = 1;

    private readonly IPlatformSubscriptionInvoiceOutbox _outbox;
    private readonly IPlatformSubscriptionInvoiceStore _store;
    private readonly IPlatformFiscalIssuerResolver _issuerResolver;
    private readonly IPlatformSubscriptionInvoicingGateway? _gateway;
    private readonly IPlatformInvoicePdfRenderer? _pdfRenderer;
    private readonly IPlatformInvoicePdfBlobStore? _pdfBlobStore;
    private readonly BillingOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PlatformSubscriptionInvoiceProcessor> _logger;

    public PlatformSubscriptionInvoiceProcessor(
        IPlatformSubscriptionInvoiceOutbox outbox,
        IPlatformSubscriptionInvoiceStore store,
        IPlatformFiscalIssuerResolver issuerResolver,
        IOptions<BillingOptions> options,
        TimeProvider timeProvider,
        ILogger<PlatformSubscriptionInvoiceProcessor> logger,
        // Optional so manual (Comprobantes en línea) mode can run before the ARCA adapter (#2d)
        // lands; automated mode fails closed without it.
        IPlatformSubscriptionInvoicingGateway? gateway = null,
        // Optional until DI registers fakes / real PDF pipeline (task-974-pdf-qr-persistence).
        IPlatformInvoicePdfRenderer? pdfRenderer = null,
        IPlatformInvoicePdfBlobStore? pdfBlobStore = null)
    {
        _outbox = outbox;
        _store = store;
        _issuerResolver = issuerResolver;
        _gateway = gateway;
        _pdfRenderer = pdfRenderer;
        _pdfBlobStore = pdfBlobStore;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<PlatformInvoicingProcessOutcome> ProcessAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(claim);
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var existing = await _store.FindByHookIdAsync(claim.HookId, cancellationToken);
        if (existing is not null)
        {
            // A crash between "invoice authorized" and "hook marked Issued" leaves this
            // convergence path; any other existing invoice is owned by the manual/reconcile
            // worker, so do not touch it (and never issue a second comprobante).
            if (existing.Status == PlatformSubscriptionInvoiceStatus.Authorized)
            {
                await _outbox.MarkIssuedAsync(claim.HookId, existing.Id, cancellationToken);
                return PlatformInvoicingProcessOutcome.Issued;
            }
            _logger.LogDebug(
                "Invoice outbox hook {HookId} already has invoice {InvoiceId} in status {Status}; not re-issuing",
                claim.HookId,
                existing.Id,
                existing.Status);
            return PlatformInvoicingProcessOutcome.Ignored;
        }

        // Security P3: the claim is the only amount source (server-side band fee snapshot).
        if (!IsValidArsAmount(claim.AmountArs))
        {
            return await FailAsync(claim, ErrorAmountInvalid, cancellationToken);
        }

        var issuer = await _issuerResolver.GetActiveAsync(_options.PlatformInvoicingEnvironment, cancellationToken);
        if (issuer is null)
        {
            _logger.LogWarning(
                "No active platform fiscal issuer for environment {Environment}; hook {HookId} fails closed",
                _options.PlatformInvoicingEnvironment,
                claim.HookId);
            return await FailAsync(claim, ErrorIssuerNotConfigured, cancellationToken);
        }

        var context = await _store.LoadContextAsync(
            claim.StoreId,
            claim.StoreSubscriptionId,
            claim.AuthorizedPaymentId,
            cancellationToken);
        if (context.SubscriptionChargeId is not { } chargeId)
        {
            _logger.LogWarning(
                "No subscription charge for authorized payment {PaymentId} (store {StoreId}); hook {HookId} fails closed",
                claim.AuthorizedPaymentId,
                claim.StoreId,
                claim.HookId);
            return await FailAsync(claim, ErrorChargeNotFound, cancellationToken);
        }

        var receiver = context.Receiver;
        if (receiver is null || receiver.CondicionIvaReceptorId <= 0)
        {
            // Receiver docs + CondicionIVAReceptorId are required before any Factura C, in manual
            // and automated mode (task-974-receptor-doc-required, fail-closed).
            _logger.LogWarning(
                "Store {StoreId} has no complete receptor profile (CUIT/DNI + IVA condition); hook {HookId} fails closed",
                claim.StoreId,
                claim.HookId);
            return await ParkNeedsReceptorAsync(claim, ErrorReceiverCuitMissing, cancellationToken);
        }

        var fiscalYearEnd = new DateOnly(now.Year, 12, 31);
        var retainUntil = FiscalArchiveGuards.ComputeRetainUntil(fiscalYearEnd, FiscalArchiveYears);

        if (issuer.IssuingMode == PlatformIssuingMode.ManualComprobantesEnLinea)
        {
            return await ParkManualAsync(
                claim,
                issuer,
                receiver,
                chargeId,
                context,
                fiscalYearEnd,
                retainUntil,
                now,
                cancellationToken);
        }

        if (_gateway is null)
        {
            _logger.LogError(
                "Automated invoicing mode is active but no ARCA adapter is registered; hook {HookId} fails closed",
                claim.HookId);
            return await FailAsync(claim, ErrorGatewayNotConfigured, cancellationToken);
        }

        return await IssueAutomatedAsync(
            claim,
            issuer,
            receiver,
            chargeId,
            context,
            fiscalYearEnd,
            retainUntil,
            now,
            cancellationToken);
    }

    private async Task<PlatformInvoicingProcessOutcome> ParkManualAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        PlatformFiscalIssuerSnapshot issuer,
        PlatformInvoiceReceiver receiver,
        Guid chargeId,
        PlatformSubscriptionInvoiceContext context,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var invoice = PlatformSubscriptionInvoice.CreatePending(
            claim.StoreId,
            claim.StoreSubscriptionId,
            chargeId,
            claim.HookId,
            claim.AuthorizedPaymentId,
            issuer.Id,
            issuer.Environment.ToString(),
            receiver.DocTipo,
            receiver.DocNro,
            receiver.Name,
            receiver.IvaCondition,
            claim.AmountArs,
            issuer.IssuingMode.ToString(),
            fiscalYearEnd,
            retainUntil,
            now,
            PlatformSubscriptionInvoiceStatus.PendingManual);
        invoice.SnapshotReceptorConditionId(receiver.CondicionIvaReceptorId);

        if (!await _store.TryAddAsync(invoice, cancellationToken))
        {
            _logger.LogInformation(
                "Invoice outbox hook {HookId} was claimed concurrently; invoice already exists",
                claim.HookId);
            return PlatformInvoicingProcessOutcome.Ignored;
        }

        _logger.LogInformation(
            "Invoice outbox hook {HookId} parked PendingManual for store {StoreId} on ptoVta {PtoVta} (no ARCA call in manual mode)",
            claim.HookId,
            claim.StoreId,
            issuer.ManualPointOfSale);
        return PlatformInvoicingProcessOutcome.PendingManual;
    }

    private async Task<PlatformInvoicingProcessOutcome> IssueAutomatedAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        PlatformFiscalIssuerSnapshot issuer,
        PlatformInvoiceReceiver receiver,
        Guid chargeId,
        PlatformSubscriptionInvoiceContext context,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var cbteTipo = issuer.DefaultCbteTipo;
        var ptoVta = issuer.ActivePointOfSale;
        // C1/C2/C3: ART business date, official window, and AFIP error 10016 (max with last
        // authorized date for this PtoVta/CbteTipo from our invoices). Park with no ARCA call
        // when the resolved date is outside the window. An audited #1266 ops re-date replaces the
        // CreatedAt-derived ART date as the basis; the worker re-checks the window before claiming,
        // so this is a second, independent gate.
        var basisDate = claim.InvoiceDateOverride ?? PlatformCbteFchWindow.ToIssueDate(claim.CreatedAtUtc);
        var lastAuthorizedDate = await _store.GetLastAuthorizedCbteFchAsync(
            issuer.Id, issuer.Environment.ToString(), ptoVta, cbteTipo, cancellationToken);
        var resolved = PlatformCbteFchWindow.ResolveIssueDate(basisDate, lastAuthorizedDate, now);
        if (resolved is not { } cbteFch)
        {
            _logger.LogWarning(
                "Invoice outbox: hook {HookId} store {StoreId} resolved CbteFch is outside the window; parked {Code} (no ARCA call)",
                claim.HookId,
                claim.StoreId,
                PlatformCbteFchWindow.ErrorOutsideCbteFchWindow);
            return await ParkNeedsReceptorAsync(
                claim, PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, cancellationToken);
        }

        long lastAuthorized;
        try
        {
            lastAuthorized = await WithGatewayTimeoutAsync(
                token => _gateway!.GetLastAuthorizedNumberAsync(issuer.Cuit, ptoVta, cbteTipo, token),
                cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Invoice outbox: last-authorized lookup timed out for issuer {IssuerId}; hook {HookId} stays Pending",
                issuer.Id,
                claim.HookId);
            return PlatformInvoicingProcessOutcome.RetryLater;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Invoice outbox: last-authorized lookup failed for issuer {IssuerId}; hook {HookId} stays Pending",
                issuer.Id,
                claim.HookId);
            return PlatformInvoicingProcessOutcome.RetryLater;
        }

        var cbteNro = Math.Max(lastAuthorized + 1, FirstCbteNro);

        var invoice = PlatformSubscriptionInvoice.CreatePending(
            claim.StoreId,
            claim.StoreSubscriptionId,
            chargeId,
            claim.HookId,
            claim.AuthorizedPaymentId,
            issuer.Id,
            issuer.Environment.ToString(),
            receiver.DocTipo,
            receiver.DocNro,
            receiver.Name,
            receiver.IvaCondition,
            claim.AmountArs,
            issuer.IssuingMode.ToString(),
            fiscalYearEnd,
            retainUntil,
            now,
            PlatformSubscriptionInvoiceStatus.PendingManual);

        // Persist the reserved number BEFORE the ARCA call (design-974 §5.1 step 4) so a crash
        // or timeout can be reconciled against the same number instead of allocating a new one.
        invoice.SnapshotReceptorConditionId(receiver.CondicionIvaReceptorId);
        invoice.AssignNumber(cbteTipo, ptoVta, cbteNro, now);

        if (!await _store.TryAddAsync(invoice, cancellationToken))
        {
            // Concurrent worker / reused reserved number: do not call ARCA; retry re-reads last + 1.
            _logger.LogInformation(
                "Invoice outbox hook {HookId} could not reserve cbteNro {CbteNro} on {PtoVta}/{CbteTipo}; another worker won",
                claim.HookId,
                cbteNro,
                ptoVta,
                cbteTipo);
            return PlatformInvoicingProcessOutcome.Ignored;
        }

        var request = new PlatformCaeRequest(
            IssuerCuit: issuer.Cuit,
            PtoVta: ptoVta,
            CbteTipo: cbteTipo,
            CbteNro: cbteNro,
            CbteFch: cbteFch,
            // Security P3: amount from the claimed hook row only (never a client body).
            ImpTotal: claim.AmountArs,
            Currency: PlatformFacturaCMoney.ArsCurrencyCode,
            Concepto: PlatformFacturaCMoney.ConceptoServicios,
            FchServDesde: context.ServicePeriodStart,
            FchServHasta: context.ServicePeriodEnd,
            FchVtoPago: cbteFch,
            ReceiverDocTipo: int.TryParse(receiver.DocTipo, out var docTipo) ? docTipo : null,
            ReceiverDocNro: long.TryParse(receiver.DocNro, out var docNro) ? docNro : null,
            AssociatedOriginal: null,
            CondicionIvaReceptorId: receiver.CondicionIvaReceptorId);

        PlatformCaeRequestResult result;
        try
        {
            result = await WithGatewayTimeoutAsync(token => _gateway!.RequestCaeAsync(request, token), cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Transport timeout: ARCA may have accepted the number — Unknown, never retry blind.
            result = new PlatformCaeRequestResult(
                PlatformCaeOutcome.Unknown, null, null, "TIMEOUT", "gateway timeout");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Invoice outbox: CAE request threw for hook {HookId} cbteNro {CbteNro}; treating as Unknown",
                claim.HookId,
                cbteNro);
            result = new PlatformCaeRequestResult(
                PlatformCaeOutcome.Unknown, null, null, "GATEWAY_ERROR", "gateway error");
        }

        switch (result.Outcome)
        {
            case PlatformCaeOutcome.Authorized:
                // Security #1256: CAE only from hardened typed FECAE parse (DTD prohibit). Gateway
                // typed fields alone are not enough; DOCTYPE/mismatch → Unknown for reconcile.
                return await PersistAuthorizedAsync(
                    claim, issuer, receiver, invoice, request, result, now, cancellationToken);

            case PlatformCaeOutcome.Rejected:
                // The DB release trigger requires the attempt audit row in the same transaction.
                await _store.MarkRejectedAsync(
                    invoice.Id,
                    BuildAttempt(claim, invoice, cbteNro,
                        PlatformSubscriptionInvoiceAttemptOutcome.RejectedClearR,
                        PlatformSubscriptionInvoiceAttemptReason.ClearRejectedR,
                        now),
                    result.ResultCode,
                    result.Observations,
                    cancellationToken);
                await _outbox.MarkFailedAsync(claim.HookId, ErrorArcaRejected, cancellationToken);
                return PlatformInvoicingProcessOutcome.Failed;

            default:
                return await RecordUnknownAsync(
                    claim, invoice, cbteNro, result.ResultCode, result.Observations, unparseable: false, cancellationToken);
        }
    }

    private async Task<PlatformInvoicingProcessOutcome> PersistAuthorizedAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        PlatformFiscalIssuerSnapshot issuer,
        PlatformInvoiceReceiver receiver,
        PlatformSubscriptionInvoice invoice,
        PlatformCaeRequest request,
        PlatformCaeRequestResult result,
        DateTime now,
        CancellationToken cancellationToken)
    {
        // 1) Hardened typed parse of the response XML (DTD prohibit; no regex).
        var parse = ArcaFecaeAuthorizedParser.TryParse(result.ResponseXml);
        if (parse.Failure is ArcaFecaeAuthorizedParser.FailureKind.UntrustedParse
            or ArcaFecaeAuthorizedParser.FailureKind.MissingRequired
            || parse.Value is null)
        {
            _logger.LogWarning(
                "Invoice outbox: FECAE response untrusted/incomplete for hook {HookId} cbteNro {CbteNro}; marking Unknown (no CAE)",
                claim.HookId,
                request.CbteNro);
            return await RecordUnknownAsync(
                claim, invoice, request.CbteNro, result.ResultCode, "FECAE_UNTRUSTED_OR_INCOMPLETE",
                unparseable: true, cancellationToken);
        }

        long? expectedDocNro = long.TryParse(receiver.DocNro, out var docNro) ? docNro : null;
        var match = ArcaFecaeAuthorizedParser.ValidateAgainstInvoice(
            parse.Value,
            expectedPtoVta: request.PtoVta,
            expectedCbteTipo: request.CbteTipo,
            expectedCbteNro: request.CbteNro,
            expectedDocNro: expectedDocNro);
        if (match != ArcaFecaeAuthorizedParser.FailureKind.None)
        {
            _logger.LogWarning(
                "Invoice outbox: FECAE field mismatch for hook {HookId} cbteNro {CbteNro}; marking Unknown (no CAE)",
                claim.HookId,
                request.CbteNro);
            return await RecordUnknownAsync(
                claim, invoice, request.CbteNro, result.ResultCode, "FECAE_FIELD_MISMATCH",
                unparseable: true, cancellationToken);
        }

        // Cross-check the gateway's typed CAE against the parsed value; disagreement → Unknown.
        if (!string.IsNullOrWhiteSpace(result.Cae)
            && !string.Equals(result.Cae.Trim(), parse.Value.Cae, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Invoice outbox: gateway CAE disagrees with parsed FECAE CAE for hook {HookId} cbteNro {CbteNro}; marking Unknown (no CAE)",
                claim.HookId,
                request.CbteNro);
            return await RecordUnknownAsync(
                claim, invoice, request.CbteNro, result.ResultCode, "FECAE_CAE_MISMATCH",
                unparseable: true, cancellationToken);
        }

        // Validated typed fields only — never take CAE from unsanitized XML text for QR/PDF.
        var cae = parse.Value.Cae;
        var caeFchVto = parse.Value.CaeFchVto;

        // 2) Archive sanitize: failure → null XML + Error log with the real reason (CAE still saved).
        // The audit marker stays out of ARCA Observations (that column archives ARCA's own Observaciones).
        var reqArchive = ArcaAuthorizeXmlArchive.SanitizeForAuthorizeArchive(
            result.RequestXml, _logger, "ArcaRequestXml", invoice.Id);
        var respArchive = ArcaAuthorizeXmlArchive.SanitizeForAuthorizeArchive(
            result.ResponseXml, _logger, "ArcaResponseXml", invoice.Id);
        var observations = result.Observations;

        // 3) QR/PDF from validated stored fields (typed CAE + request/receiver), never from XML.
        var (qrJson, qrUrl) = TryBuildQr(issuer, receiver, request, cae);
        var pdfBlobUri = await TryRenderAndStorePdfAsync(
            issuer,
            receiver,
            invoice.Id,
            request,
            cae,
            caeFchVto,
            qrJson,
            qrUrl,
            cancellationToken);

        var authorization = new PlatformInvoiceAuthorization(
            Cae: cae,
            CaeFchVto: caeFchVto,
            CbteFch: request.CbteFch,
            QrJson: qrJson,
            QrUrl: qrUrl,
            ArcaResultCode: result.ResultCode,
            Observations: observations,
            PdfBlobUri: pdfBlobUri,
            ArcaRequestXml: reqArchive.SanitizedXml,
            ArcaResponseXml: respArchive.SanitizedXml);

        await _store.MarkAuthorizedAsync(invoice.Id, authorization, cancellationToken);
        await _outbox.MarkIssuedAsync(claim.HookId, invoice.Id, cancellationToken);

        _logger.LogInformation(
            "Invoice outbox issued Factura C {CbteTipo}-{PtoVta}-{CbteNro} for hook {HookId} (CAE/QR/PDF/XML persisted)",
            request.CbteTipo,
            request.PtoVta,
            request.CbteNro,
            claim.HookId);
        return PlatformInvoicingProcessOutcome.Issued;
    }

    /// <summary>
    /// Builds the PDF from authorized fields (RG 1415 / RG 4892) and stores the blob.
    /// Never fails the authorize path — CAE/QR/XML still persist if rendering fails.
    /// </summary>
    private async Task<string?> TryRenderAndStorePdfAsync(
        PlatformFiscalIssuerSnapshot issuer,
        PlatformInvoiceReceiver receiver,
        Guid invoiceId,
        PlatformCaeRequest request,
        string cae,
        DateOnly caeFchVto,
        string? qrJson,
        string? qrUrl,
        CancellationToken cancellationToken)
    {
        if (_pdfRenderer is null || _pdfBlobStore is null)
            return null;
        if (string.IsNullOrWhiteSpace(qrJson) || string.IsNullOrWhiteSpace(qrUrl))
            return null;

        try
        {
            int? docTipo = int.TryParse(receiver.DocTipo, out var parsedTipo) ? parsedTipo : null;
            long? docNro = long.TryParse(receiver.DocNro, out var parsedNro) ? parsedNro : null;
            var pdf = await _pdfRenderer.RenderAsync(
                new PlatformInvoicePdfRequest(
                    IssuerCuit: issuer.Cuit,
                    IssuerLegalName: issuer.LegalName,
                    InvoiceLetter: issuer.DefaultInvoiceLetter,
                    CbteTipo: request.CbteTipo,
                    PtoVta: request.PtoVta,
                    CbteNro: request.CbteNro,
                    CbteFch: request.CbteFch,
                    AmountArs: request.ImpTotal,
                    Currency: request.Currency,
                    ReceiverName: receiver.Name,
                    ReceiverDocTipo: docTipo,
                    ReceiverDocNro: docNro,
                    Cae: cae,
                    CaeFchVto: caeFchVto,
                    QrUrl: qrUrl,
                    QrJson: qrJson),
                cancellationToken);
            return await _pdfBlobStore.StoreAsync(invoiceId, pdf.PdfBytes, pdf.ContentType, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Invoice outbox: PDF render/store failed for invoice {InvoiceId}; persisting CAE/QR/XML without PDF",
                invoiceId);
            return null;
        }
    }

    private async Task<PlatformInvoicingProcessOutcome> RecordUnknownAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        PlatformSubscriptionInvoice invoice,
        long cbteNro,
        string? resultCode,
        string? observations,
        bool unparseable,
        CancellationToken cancellationToken)
    {
        var note = string.IsNullOrWhiteSpace(observations) ? resultCode : observations;
        await _store.MarkUnknownAsync(invoice.Id, note, cancellationToken);
        // Hook outcome first: a failed audit insert must not leave the hook Pending forever
        // (invoice Unknown already parks it out of the claim query).
        await _outbox.MarkFailedAsync(claim.HookId, ErrorArcaUnknown, cancellationToken);
        await TryAddAttemptAsync(
            claim,
            invoice,
            cbteNro,
            PlatformSubscriptionInvoiceAttemptOutcome.EnteredUnknown,
            unparseable
                ? PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable
                : PlatformSubscriptionInvoiceAttemptReason.WsfeTimeout,
            _timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);

        _logger.LogWarning(
            "Invoice outbox: hook {HookId} cbteNro {CbteNro} is Unknown (result {ResultCode}); number stays reserved for reconcile",
            claim.HookId,
            cbteNro,
            resultCode);
        return PlatformInvoicingProcessOutcome.Unknown;
    }

    private static PlatformSubscriptionInvoiceAttempt BuildAttempt(
        PlatformSubscriptionInvoiceHookClaim claim,
        PlatformSubscriptionInvoice invoice,
        long attemptedCbteNro,
        PlatformSubscriptionInvoiceAttemptOutcome outcome,
        PlatformSubscriptionInvoiceAttemptReason reason,
        DateTime now) =>
        PlatformSubscriptionInvoiceAttempt.Create(
            claim.StoreId,
            invoice.Id,
            PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(attemptedCbteNro, "issue", 1),
            attemptedCbteNro,
            outcome,
            reason,
            invoice.FiscalYearEnd,
            invoice.RetainUntil,
            now);

    private async Task TryAddAttemptAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        PlatformSubscriptionInvoice invoice,
        long attemptedCbteNro,
        PlatformSubscriptionInvoiceAttemptOutcome outcome,
        PlatformSubscriptionInvoiceAttemptReason reason,
        DateTime now,
        CancellationToken cancellationToken)
    {
        try
        {
            await _store.AddAttemptAsync(
                BuildAttempt(claim, invoice, attemptedCbteNro, outcome, reason, now),
                cancellationToken);
        }
        catch (DomainValidationException ex)
        {
            // Audit best-effort for the non-releasing Unknown path; never lose the transition.
            _logger.LogError(ex, "Invoice outbox: could not build attempt audit for hook {HookId}", claim.HookId);
        }
    }

    private async Task<PlatformInvoicingProcessOutcome> FailAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        string errorCode,
        CancellationToken cancellationToken)
    {
        await _outbox.MarkFailedAsync(claim.HookId, errorCode, cancellationToken);
        return PlatformInvoicingProcessOutcome.Failed;
    }

    private async Task<PlatformInvoicingProcessOutcome> ParkNeedsReceptorAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        string errorCode,
        CancellationToken cancellationToken)
    {
        var parked = await _outbox.MarkNeedsReceptorAsync(
            claim.HookId,
            claim.StoreId,
            errorCode,
            claim.LeaseUntilUtc,
            cancellationToken);
        // CAS miss: another worker already issued, failed, re-leased, or parked this hook.
        return parked
            ? PlatformInvoicingProcessOutcome.ParkedForReview
            : PlatformInvoicingProcessOutcome.Ignored;
    }

    private (string? QrJson, string? QrUrl) TryBuildQr(
        PlatformFiscalIssuerSnapshot issuer,
        PlatformInvoiceReceiver receiver,
        PlatformCaeRequest request,
        string cae)
    {
        try
        {
            var built = PlatformArcaQrPayloadBuilder.Build(
                BuildQrPayload(issuer, receiver, request, cae),
                _options.PlatformInvoicingQrBaseUrl);
            return (built.QrJson, built.QrUrl);
        }
        catch (Exception ex)
        {
            // Never lose an authorized CAE over the QR rendering; PDF/QR re-render is #2e.
            _logger.LogError(
                ex,
                "Invoice outbox: QR build failed for cbteNro {CbteNro}; persisting CAE without QR",
                request.CbteNro);
            return (null, null);
        }
    }

    private static PlatformArcaQrPayload BuildQrPayload(
        PlatformFiscalIssuerSnapshot issuer,
        PlatformInvoiceReceiver receiver,
        PlatformCaeRequest request,
        string cae) =>
        new(
            Fecha: request.CbteFch,
            IssuerCuit: issuer.Cuit,
            PtoVta: request.PtoVta,
            TipoCmp: request.CbteTipo,
            NroCmp: request.CbteNro,
            Importe: request.ImpTotal,
            Moneda: PlatformFacturaCMoney.PesMonId,
            Ctz: PlatformFacturaCMoney.PesCotizacion,
            TipoDocRec: request.ReceiverDocTipo,
            NroDocRec: request.ReceiverDocNro,
            TipoCodAut: PlatformArcaQrPayloadBuilder.TipoCodAutCae,
            CodAut: cae);

    private async Task<T> WithGatewayTimeoutAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        var seconds = _options.PlatformInvoicingGatewayTimeoutSeconds <= 0
            ? 30
            : _options.PlatformInvoicingGatewayTimeoutSeconds;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        return await operation(timeout.Token);
    }

    private static bool IsValidArsAmount(decimal amountArs)
    {
        try
        {
            PlatformFacturaCMoney.EnsureArsAmount(amountArs);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
