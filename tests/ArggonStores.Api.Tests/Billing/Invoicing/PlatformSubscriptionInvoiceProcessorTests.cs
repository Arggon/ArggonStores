using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Billing.Sandbox;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>
/// #974 / 2b: <see cref="PlatformSubscriptionInvoiceProcessor"/> unit matrix on in-memory fakes
/// (manual vs automated mode, Security P3 amount-from-claim, single issue per hook, ARCA failure
/// containment, and independence from the charge/access apply path).
/// </summary>
public class PlatformSubscriptionInvoiceProcessorTests
{
    private static readonly Guid StoreId = Guid.Parse("974c0001-0000-4000-8000-000000000001");
    private static readonly Guid SubscriptionId = Guid.Parse("974c0002-0000-4000-8000-000000000002");
    private static readonly Guid ChargeId = Guid.Parse("974c0003-0000-4000-8000-000000000003");
    private static readonly DateTime Now = new(2026, 11, 6, 12, 0, 0, DateTimeKind.Utc);
    private const string PaymentId = "pay-974c-1";
    private const string IssuerCuit = "20111111112";

    private static PlatformSubscriptionInvoiceHookClaim NewClaim(
        decimal amountArs = 1234.56m,
        DateTime? createdAtUtc = null,
        DateOnly? invoiceDateOverride = null) => new(
        HookId: Guid.NewGuid(),
        StoreId: StoreId,
        StoreSubscriptionId: SubscriptionId,
        AuthorizedPaymentId: PaymentId,
        AmountArs: amountArs,
        CreatedAtUtc: createdAtUtc ?? Now,
        LeaseUntilUtc: Now.AddMinutes(5),
        InvoiceDateOverride: invoiceDateOverride);

    private static PlatformSubscriptionInvoiceContext NewContext() => new(
        SubscriptionChargeId: ChargeId,
        Receiver: new PlatformInvoiceReceiver("80", IssuerCuit, "Receiver SA", "Monotributo", CondicionIvaReceptorId: 91),
        ServicePeriodStart: new DateOnly(2026, 10, 1),
        ServicePeriodEnd: new DateOnly(2026, 10, 31));

    private static PlatformFiscalIssuerSnapshot NewIssuer(PlatformIssuingMode mode) =>
        PlatformFiscalIssuerSnapshot.Create(
            id: Guid.NewGuid(),
            code: "processor-issuer",
            cuit: IssuerCuit,
            legalName: "Processor Issuer",
            ivaCondition: PlatformIssuerIvaCondition.Monotributo,
            defaultInvoiceLetter: "C",
            defaultCbteTipo: PlatformFacturaCMoney.FacturaCCbteTipo,
            defaultCreditNoteCbteTipo: PlatformFacturaCMoney.NotaCreditoCCbteTipo,
            manualPointOfSale: 1,
            automatedRecePointOfSale: 2,
            environment: PlatformFiscalEnvironment.Homologacion,
            issuingMode: mode,
            keyVaultCertName: mode == PlatformIssuingMode.AutomatedRece ? "platform-arca-issuer" : null,
            keyVaultCertVersion: mode == PlatformIssuingMode.AutomatedRece ? "v1" : null,
            isActive: true);

    private static (PlatformSubscriptionInvoiceProcessor Processor,
        FakePlatformSubscriptionInvoiceOutbox Outbox,
        FakeInvoiceStore Store,
        RecordingGateway Gateway,
        FakePlatformFiscalIssuerResolver Resolver) NewHarness(
            PlatformIssuingMode mode,
            PlatformSubscriptionInvoiceContext? context = null,
            DateTime? now = null)
    {
        var outbox = new FakePlatformSubscriptionInvoiceOutbox();
        var store = new FakeInvoiceStore(context ?? NewContext());
        var gateway = new RecordingGateway();
        var resolver = new FakePlatformFiscalIssuerResolver();
        resolver.SetActive(NewIssuer(mode));
        var processor = new PlatformSubscriptionInvoiceProcessor(
            outbox,
            store,
            resolver,
            Options.Create(new BillingOptions()),
            new FakeTimeProvider(now ?? Now),
            NullLogger<PlatformSubscriptionInvoiceProcessor>.Instance,
            gateway);
        return (processor, outbox, store, gateway, resolver);
    }

    private static async Task<PlatformSubscriptionInvoiceHookClaim> EnqueueAndClaimAsync(
        FakePlatformSubscriptionInvoiceOutbox outbox,
        PlatformSubscriptionInvoiceHookClaim claim)
    {
        outbox.Enqueue(claim);
        var claimed = await outbox.ClaimPendingAsync(10);
        return Assert.Single(claimed);
    }

    [Fact]
    public async Task ManualMode_ParksPendingManualInvoice_AndNeverCallsGateway()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) =
            NewHarness(PlatformIssuingMode.ManualComprobantesEnLinea);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.PendingManual, outcome);
        var invoice = Assert.Single(store.Invoices);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.PendingManual, invoice.Status);
        Assert.Equal(claim.AmountArs, invoice.AmountArs);
        Assert.Equal(claim.HookId, invoice.SubscriptionInvoiceHookId);
        Assert.Null(invoice.CbteNro);
        Assert.Equal(0, gateway.RequestCaeCalls);
        Assert.Equal(0, gateway.GetLastAuthorizedCalls);
        // Hook stays Pending for the manual record-CAE path; no outcome was written.
        Assert.Equal("Pending", outbox.Snapshot().Single().Status);
    }

    [Fact]
    public async Task ManualMode_WorksWithoutGatewayAdapter()
    {
        // Phase-1 manual path must not require the ARCA adapter (#2d).
        var claim = NewClaim();
        var outbox = new FakePlatformSubscriptionInvoiceOutbox();
        var store = new FakeInvoiceStore(NewContext());
        var resolver = new FakePlatformFiscalIssuerResolver();
        resolver.SetActive(NewIssuer(PlatformIssuingMode.ManualComprobantesEnLinea));
        var processor = new PlatformSubscriptionInvoiceProcessor(
            outbox,
            store,
            resolver,
            Options.Create(new BillingOptions()),
            new FakeTimeProvider(Now),
            NullLogger<PlatformSubscriptionInvoiceProcessor>.Instance);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.PendingManual, outcome);
        Assert.Single(store.Invoices);
    }

    [Fact]
    public async Task AutomatedMode_WithoutGatewayAdapter_FailsClosed()
    {
        var claim = NewClaim();
        var outbox = new FakePlatformSubscriptionInvoiceOutbox();
        var store = new FakeInvoiceStore(NewContext());
        var resolver = new FakePlatformFiscalIssuerResolver();
        resolver.SetActive(NewIssuer(PlatformIssuingMode.AutomatedRece));
        var processor = new PlatformSubscriptionInvoiceProcessor(
            outbox,
            store,
            resolver,
            Options.Create(new BillingOptions()),
            new FakeTimeProvider(Now),
            NullLogger<PlatformSubscriptionInvoiceProcessor>.Instance);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.Failed, outcome);
        Assert.Empty(store.Invoices);
        Assert.Equal(
            PlatformSubscriptionInvoiceProcessor.ErrorGatewayNotConfigured,
            outbox.Snapshot().Single().LastErrorCode);
    }

    [Fact]
    public async Task ManualMode_ExistingInvoice_IsIdempotent_AndDoesNotIssueAgain()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) =
            NewHarness(PlatformIssuingMode.ManualComprobantesEnLinea);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);
        await processor.ProcessAsync(claimed);

        var second = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.Ignored, second);
        Assert.Single(store.Invoices);
        Assert.Equal(0, gateway.RequestCaeCalls);
    }

    [Fact]
    public async Task AutomatedMode_CallsGatewayOnce_WithAmountFromClaimedHook()
    {
        var claim = NewClaim(amountArs: 1234.56m);
        var (processor, outbox, store, gateway, _) =
            NewHarness(PlatformIssuingMode.AutomatedRece);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.Issued, outcome);
        var request = Assert.Single(gateway.Requests);
        // Security P3: the amount comes from the claimed hook, never from a client/other body.
        Assert.Equal(claim.AmountArs, request.ImpTotal);
        Assert.Equal(PlatformFacturaCMoney.FacturaCCbteTipo, request.CbteTipo);
        Assert.Equal(2, request.PtoVta); // AutomatedRecePointOfSale
        Assert.Equal(1L, request.CbteNro);
        Assert.Equal(1, gateway.RequestCaeCalls);

        var invoice = Assert.Single(store.Invoices);
        Assert.Equal(claim.AmountArs, invoice.AmountArs);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, invoice.Status);
        Assert.NotNull(store.Authorization);
        Assert.Equal(claim.HookId, invoice.SubscriptionInvoiceHookId);

        // QR is persisted with the CAE (RG 4892).
        Assert.False(string.IsNullOrWhiteSpace(store.Authorization!.QrJson));
        Assert.False(string.IsNullOrWhiteSpace(store.Authorization.QrUrl));

        var snapshot = outbox.Snapshot().Single();
        Assert.Equal("Issued", snapshot.Status);
        Assert.Equal(invoice.Id, snapshot.FiscalDocumentId);
    }

    [Fact]
    public async Task AutomatedMode_SecondWorkerAfterLeaseExpiry_DoesNotIssueTwice()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, resolver) =
            NewHarness(PlatformIssuingMode.AutomatedRece);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);
        await processor.ProcessAsync(claimed);
        Assert.Equal(1, gateway.RequestCaeCalls);

        // Simulate a second instance that claimed the same hook after a crash/lease expiry:
        // it sees the existing (Authorized) invoice and converges the hook instead of re-issuing.
        var secondOutbox = new FakePlatformSubscriptionInvoiceOutbox();
        secondOutbox.Enqueue(claim);
        var secondProcessor = new PlatformSubscriptionInvoiceProcessor(
            secondOutbox,
            store,
            resolver,
            Options.Create(new BillingOptions()),
            new FakeTimeProvider(Now),
            NullLogger<PlatformSubscriptionInvoiceProcessor>.Instance,
            gateway);

        var outcome = await secondProcessor.ProcessAsync(claim);

        Assert.Equal(PlatformInvoicingProcessOutcome.Issued, outcome);
        Assert.Equal(1, gateway.RequestCaeCalls); // no double-issue
        Assert.Single(store.Invoices);
        Assert.Equal("Issued", secondOutbox.Snapshot().Single().Status);
    }

    [Fact]
    public async Task AutomatedMode_ConcurrentWorkerWonInsert_DoesNotCallGateway()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) =
            NewHarness(PlatformIssuingMode.AutomatedRece);
        store.TryAddResult = false;
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.Ignored, outcome);
        Assert.Equal(0, gateway.RequestCaeCalls);
        Assert.Equal("Pending", outbox.Snapshot().Single().Status);
    }

    [Fact]
    public async Task AutomatedMode_GatewayThrows_MarksHookFailedAndInvoiceUnknown_WithoutThrowing()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) =
            NewHarness(PlatformIssuingMode.AutomatedRece);
        gateway.ThrowOnRequest = true;
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.Unknown, outcome);
        var invoice = Assert.Single(store.Invoices);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Unknown, invoice.Status);
        Assert.Equal(1L, invoice.CbteNro); // reserved, never released blindly
        var attempt = Assert.Single(store.Attempts);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptOutcome.EnteredUnknown, attempt.Outcome);
        var snapshot = outbox.Snapshot().Single();
        Assert.Equal("Failed", snapshot.Status);
        Assert.Equal(PlatformSubscriptionInvoiceProcessor.ErrorArcaUnknown, snapshot.LastErrorCode);
    }

    [Fact]
    public async Task AutomatedMode_Rejected_MarksRejected_ReleasesNumber_AndWritesAttempt()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) =
            NewHarness(PlatformIssuingMode.AutomatedRece);
        gateway.Outcome = PlatformCaeOutcome.Rejected;
        gateway.ResultCode = "R";
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.Failed, outcome);
        var invoice = Assert.Single(store.Invoices);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Rejected, invoice.Status);
        Assert.Null(invoice.CbteNro); // R releases the number (gap-free)
        var attempt = Assert.Single(store.Attempts);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptOutcome.RejectedClearR, attempt.Outcome);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptReason.ClearRejectedR, attempt.ReasonCode);
        Assert.Equal("Failed", outbox.Snapshot().Single().Status);
        Assert.Equal(PlatformSubscriptionInvoiceProcessor.ErrorArcaRejected, outbox.Snapshot().Single().LastErrorCode);
    }

    [Fact]
    public async Task AutomatedMode_ExplicitUnknown_KeepsNumber_ForReconcile()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) =
            NewHarness(PlatformIssuingMode.AutomatedRece);
        gateway.Outcome = PlatformCaeOutcome.Unknown;
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.Unknown, outcome);
        var invoice = Assert.Single(store.Invoices);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Unknown, invoice.Status);
        Assert.Equal(1L, invoice.CbteNro);
        Assert.Single(store.Attempts);
        Assert.Equal(PlatformSubscriptionInvoiceProcessor.ErrorArcaUnknown, outbox.Snapshot().Single().LastErrorCode);
    }

    [Fact]
    public async Task AutomatedMode_SendsCondicionIvaReceptorId_OnTheCaeRequest()
    {
        // task-974-receptor-doc-required: from 01/12/2026 ARCA rejects a CAE request without it (10246).
        var claim = NewClaim();
        var (processor, outbox, _, gateway, _) = NewHarness(PlatformIssuingMode.AutomatedRece);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        Assert.Equal(PlatformInvoicingProcessOutcome.Issued, await processor.ProcessAsync(claimed));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal(91, request.CondicionIvaReceptorId);
    }

    [Fact]
    public async Task DniReceiver_IssuesWithDocTipo96()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) = NewHarness(
            PlatformIssuingMode.AutomatedRece,
            context: NewContext() with
            {
                Receiver = new PlatformInvoiceReceiver("96", "12345678", "Ana Pérez", "ConsumidorFinal", CondicionIvaReceptorId: 94),
            });
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        Assert.Equal(PlatformInvoicingProcessOutcome.Issued, await processor.ProcessAsync(claimed));

        var request = Assert.Single(gateway.Requests);
        Assert.Equal(96, request.ReceiverDocTipo);
        Assert.Equal(12345678L, request.ReceiverDocNro);
        Assert.Equal(94, request.CondicionIvaReceptorId);
        var invoice = Assert.Single(store.Invoices);
        Assert.Equal("96", invoice.ReceiverDocTipo);
        Assert.Equal("ConsumidorFinal", invoice.ReceiverIvaCondition);
    }

    [Theory]
    [InlineData(PlatformIssuingMode.AutomatedRece)]
    [InlineData(PlatformIssuingMode.ManualComprobantesEnLinea)]
    public async Task ReceiverWithoutCondicionIvaReceptorId_FailsClosed_InBothModes(PlatformIssuingMode mode)
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) = NewHarness(
            mode,
            context: NewContext() with
            {
                Receiver = new PlatformInvoiceReceiver("80", IssuerCuit, "Receiver SA", "Monotributo", CondicionIvaReceptorId: 0),
            });
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        Assert.Equal(PlatformInvoicingProcessOutcome.ParkedForReview, await processor.ProcessAsync(claimed));

        Assert.Empty(store.Invoices);
        Assert.Equal(0, gateway.RequestCaeCalls);
        Assert.Equal(0, gateway.GetLastAuthorizedCalls);
        var snap = outbox.Snapshot().Single();
        Assert.Equal("NeedsReceptor", snap.Status);
        Assert.Equal(
            PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing,
            snap.LastErrorCode);
    }

    [Fact]
    public async Task MissingReceiver_FailsClosed_WithoutGatewayCall()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) = NewHarness(
            PlatformIssuingMode.AutomatedRece,
            context: NewContext() with { Receiver = null });
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.ParkedForReview, outcome);
        Assert.Empty(store.Invoices);
        Assert.Equal(0, gateway.RequestCaeCalls);
        Assert.Equal(0, gateway.GetLastAuthorizedCalls);
        var snap = outbox.Snapshot().Single();
        Assert.Equal("NeedsReceptor", snap.Status);
        Assert.Equal(
            PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing,
            snap.LastErrorCode);
    }

    [Fact]
    public async Task MissingIssuer_FailsClosed_WithoutGatewayCall()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, resolver) =
            NewHarness(PlatformIssuingMode.AutomatedRece);
        resolver.Clear(PlatformFiscalEnvironment.Homologacion);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var outcome = await processor.ProcessAsync(claimed);

        Assert.Equal(PlatformInvoicingProcessOutcome.Failed, outcome);
        Assert.Empty(store.Invoices);
        Assert.Equal(0, gateway.RequestCaeCalls);
        Assert.Equal(
            PlatformSubscriptionInvoiceProcessor.ErrorIssuerNotConfigured,
            outbox.Snapshot().Single().LastErrorCode);
    }

    [Fact]
    public async Task InvalidAmountFromClaim_FailsClosed_WithoutGatewayCall()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) =
            NewHarness(PlatformIssuingMode.AutomatedRece);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);
        // A claim row carrying a zero/negative amount (bad server data) must fail closed even
        // though the enqueue fake only accepts valid amounts.
        var tampered = claimed with { AmountArs = 0m };

        var outcome = await processor.ProcessAsync(tampered);

        Assert.Equal(PlatformInvoicingProcessOutcome.Failed, outcome);
        Assert.Empty(store.Invoices);
        Assert.Equal(0, gateway.RequestCaeCalls);
        Assert.Equal(
            PlatformSubscriptionInvoiceProcessor.ErrorAmountInvalid,
            outbox.Snapshot().Single().LastErrorCode);
    }

    [Fact]
    public async Task SlowGateway_DoesNotBlock_ChargeApplyPath()
    {
        var claim = NewClaim();
        var (processor, outbox, _, gateway, _) = NewHarness(PlatformIssuingMode.AutomatedRece);
        gateway.BlockRequests = true;
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        var worker = processor.ProcessAsync(claimed);
        await gateway.WaitUntilRequestStartedAsync(TimeSpan.FromSeconds(5));

        // The billing charge/access path appends the hook and returns; it never awaits the
        // worker/gateway (design-974 §3: access never blocked on ARCA latency).
        var ledger = new Mock<ISubscriptionBillingLedger>();
        SubscriptionInvoiceHook? appendedHook = null;
        ledger.Setup(l => l.ChargeExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        ledger.Setup(l => l.AddHookAsync(It.IsAny<SubscriptionInvoiceHook>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionInvoiceHook, CancellationToken>((hook, _) => appendedHook = hook)
            .Returns(Task.CompletedTask);
        var subscriptions = new Mock<IStoreSubscriptionRepository>();
        var apply = new ApplySubscriptionPayment(
            ledger.Object,
            subscriptions.Object,
            NullLogger<ApplySubscriptionPayment>.Instance);

        var subscription = BillingSandboxFixtures.ActivePaidWithPreapproval(Now, "preapproval-974c");
        var payment = new PlatformPaymentSnapshot
        {
            Id = PaymentId,
            Status = "approved",
            InvoiceStatus = "processed",
            PreapprovalId = subscription.MpPreapprovalId!,
            ExternalReference = $"store:{StoreId}",
            TransactionAmount = claim.AmountArs,
        };

        var applyTask = apply.ApplyAuthorizedPaymentAsync(subscription, payment, null, Now);
        var completed = await Task.WhenAny(applyTask, Task.Delay(TimeSpan.FromSeconds(2)));

        Assert.Same(applyTask, completed);
        await applyTask;
        Assert.NotNull(appendedHook);
        Assert.Equal(PaymentId, appendedHook!.AuthorizedPaymentId);

        gateway.ReleaseBlockedRequests();
        var outcome = await worker;
        Assert.Equal(PlatformInvoicingProcessOutcome.Issued, outcome);
    }

    /// <summary>In-memory invoice store tracking the transitions the worker drives.</summary>
    [Fact]
    public async Task AutoIssue_BumpsCbteFch_ToLastAuthorizedDate_WhenInsideWindow()
    {
        var hookCreated = new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc);
        var now = new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Utc);
        var lastAuth = new DateOnly(2026, 11, 12);
        var claim = NewClaim(createdAtUtc: hookCreated);
        var (processor, outbox, store, gateway, _) = NewHarness(PlatformIssuingMode.AutomatedRece, now: now);
        store.LastAuthorizedCbteFch = lastAuth;
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        Assert.Equal(PlatformInvoicingProcessOutcome.Issued, await processor.ProcessAsync(claimed));
        Assert.Equal(1, gateway.RequestCaeCalls);
        Assert.Equal(lastAuth, Assert.Single(gateway.Requests).CbteFch);
        Assert.Equal(91, store.Invoices.Single().CondicionIvaReceptorId);
    }

    [Fact]
    public async Task AutoIssue_TreatsAuditedInvoiceDateOverride_AsTheCbteFchBasis()
    {
        // #1266 ops re-date: the hook's CreatedAt is 20 days old (outside the window), but the
        // audited override is today's ART date, so the processor issues with it (no backdating).
        var hookCreated = new DateTime(2026, 11, 3, 15, 0, 0, DateTimeKind.Utc);
        var now = new DateTime(2026, 11, 23, 15, 0, 0, DateTimeKind.Utc);
        var overrideDate = PlatformCbteFchWindow.ToIssueDate(now);
        var claim = NewClaim(createdAtUtc: hookCreated, invoiceDateOverride: overrideDate);
        var (processor, outbox, store, gateway, _) = NewHarness(PlatformIssuingMode.AutomatedRece, now: now);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);
        Assert.Equal(overrideDate, claimed.InvoiceDateOverride);

        Assert.Equal(PlatformInvoicingProcessOutcome.Issued, await processor.ProcessAsync(claimed));

        Assert.Equal(1, gateway.RequestCaeCalls);
        Assert.Equal(overrideDate, Assert.Single(gateway.Requests).CbteFch);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, store.Invoices.Single().Status);
    }

    [Fact]
    public async Task AutoIssue_ParksNeedsReceptor_WhenResolvedCbteFchOutsideWindow_WithoutArcaCall()
    {
        var hookCreated = new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc);
        var now = new DateTime(2026, 11, 23, 15, 0, 0, DateTimeKind.Utc);
        var lastAuth = new DateOnly(2026, 11, 12); // 12→23 is 11 days
        var claim = NewClaim(createdAtUtc: hookCreated);
        var (processor, outbox, store, gateway, _) = NewHarness(PlatformIssuingMode.AutomatedRece, now: now);
        store.LastAuthorizedCbteFch = lastAuth;
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        Assert.Equal(PlatformInvoicingProcessOutcome.ParkedForReview, await processor.ProcessAsync(claimed));
        Assert.Empty(store.Invoices);
        Assert.Equal(0, gateway.RequestCaeCalls);
        Assert.Equal(0, gateway.GetLastAuthorizedCalls);
        var snap = outbox.Snapshot().Single();
        Assert.Equal("NeedsReceptor", snap.Status);
        Assert.Equal(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, snap.LastErrorCode);
    }

    [Fact]
    public async Task AutoIssue_WindowUsesArtDate_UtcMidnightEdgeParks()
    {
        // 2026-11-10 02:30 UTC = 2026-11-09 23:30 ART. 2026-11-20 03:30 UTC = 2026-11-20 00:30 ART.
        // ART delta is 11 days (outside); UTC calendar delta is 10 days (would have been inside).
        var hookCreated = new DateTime(2026, 11, 10, 2, 30, 0, DateTimeKind.Utc);
        var now = new DateTime(2026, 11, 20, 3, 30, 0, DateTimeKind.Utc);
        var claim = NewClaim(createdAtUtc: hookCreated);
        var (processor, outbox, store, gateway, _) = NewHarness(PlatformIssuingMode.AutomatedRece, now: now);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        Assert.Equal(PlatformInvoicingProcessOutcome.ParkedForReview, await processor.ProcessAsync(claimed));
        Assert.Empty(store.Invoices);
        Assert.Equal(0, gateway.RequestCaeCalls);
        Assert.Equal(0, gateway.GetLastAuthorizedCalls);
        Assert.Equal(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, outbox.Snapshot().Single().LastErrorCode);
    }

    [Fact]
    public async Task ManualMode_SnapshotsCondicionIvaReceptorId()
    {
        var claim = NewClaim();
        var (processor, outbox, store, gateway, _) =
            NewHarness(PlatformIssuingMode.ManualComprobantesEnLinea);
        var claimed = await EnqueueAndClaimAsync(outbox, claim);

        Assert.Equal(PlatformInvoicingProcessOutcome.PendingManual, await processor.ProcessAsync(claimed));
        Assert.Equal(0, gateway.RequestCaeCalls);
        Assert.Equal(91, store.Invoices.Single().CondicionIvaReceptorId);
    }

    private sealed class FakeInvoiceStore : IPlatformSubscriptionInvoiceStore
    {
        private readonly PlatformSubscriptionInvoiceContext _context;

        public FakeInvoiceStore(PlatformSubscriptionInvoiceContext context) => _context = context;

        public List<PlatformSubscriptionInvoice> Invoices { get; } = [];
        public List<PlatformSubscriptionInvoiceAttempt> Attempts { get; } = [];
        public PlatformInvoiceAuthorization? Authorization { get; private set; }
        public bool TryAddResult { get; set; } = true;
        public DateOnly? LastAuthorizedCbteFch { get; set; }

        public Task<PlatformSubscriptionInvoice?> FindByHookIdAsync(
            Guid hookId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Invoices.FirstOrDefault(i => i.SubscriptionInvoiceHookId == hookId));

        public Task<PlatformSubscriptionInvoiceContext> LoadContextAsync(
            Guid storeId,
            Guid storeSubscriptionId,
            string authorizedPaymentId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_context);

        public Task<bool> TryAddAsync(
            PlatformSubscriptionInvoice invoice,
            CancellationToken cancellationToken = default)
        {
            if (!TryAddResult)
                return Task.FromResult(false);
            Invoices.Add(invoice);
            return Task.FromResult(true);
        }

        public Task MarkAuthorizedAsync(
            Guid invoiceId,
            PlatformInvoiceAuthorization authorization,
            CancellationToken cancellationToken = default)
        {
            Authorization = authorization;
            Invoices.Single(i => i.Id == invoiceId).MarkAuthorized(
                authorization.Cae,
                authorization.CaeFchVto,
                authorization.CbteFch,
                authorization.QrJson,
                authorization.QrUrl,
                Now,
                arcaResultCode: authorization.ArcaResultCode,
                observations: authorization.Observations);
            return Task.CompletedTask;
        }

        public Task MarkRejectedAsync(
            Guid invoiceId,
            PlatformSubscriptionInvoiceAttempt attempt,
            string? arcaResultCode,
            string? observations,
            CancellationToken cancellationToken = default)
        {
            Attempts.Add(attempt);
            Invoices.Single(i => i.Id == invoiceId).MarkRejected(arcaResultCode, observations, Now);
            return Task.CompletedTask;
        }

        public Task MarkUnknownAsync(
            Guid invoiceId,
            string? observations,
            CancellationToken cancellationToken = default)
        {
            Invoices.Single(i => i.Id == invoiceId).MarkUnknown(observations, Now);
            return Task.CompletedTask;
        }

        public Task AddAttemptAsync(
            PlatformSubscriptionInvoiceAttempt attempt,
            CancellationToken cancellationToken = default)
        {
            Attempts.Add(attempt);
            return Task.CompletedTask;
        }

        public Task<DateOnly?> GetLastAuthorizedCbteFchAsync(
            Guid issuerId,
            string environment,
            int ptoVta,
            int cbteTipo,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(LastAuthorizedCbteFch);
    }

    /// <summary>Gateway double capturing requests and scripting failure modes.</summary>
    private sealed class RecordingGateway : IPlatformSubscriptionInvoicingGateway
    {
        private readonly TaskCompletionSource _requestStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public PlatformCaeOutcome Outcome { get; set; } = PlatformCaeOutcome.Authorized;
        public string? ResultCode { get; set; }
        public bool ThrowOnRequest { get; set; }
        public bool BlockRequests { get; set; }
        public int GetLastAuthorizedCalls { get; private set; }
        public int RequestCaeCalls { get; private set; }
        public List<PlatformCaeRequest> Requests { get; } = [];

        public Task<long> GetLastAuthorizedNumberAsync(
            string issuerCuit,
            int ptoVta,
            int cbteTipo,
            CancellationToken cancellationToken = default)
        {
            GetLastAuthorizedCalls++;
            return Task.FromResult(0L);
        }

        public async Task<PlatformCaeRequestResult> RequestCaeAsync(
            PlatformCaeRequest request,
            CancellationToken cancellationToken = default)
        {
            RequestCaeCalls++;
            Requests.Add(request);
            _requestStarted.TrySetResult();
            if (BlockRequests)
                await _release.Task.WaitAsync(cancellationToken);

            if (ThrowOnRequest)
                throw new HttpRequestException("gateway down");

            return Outcome switch
            {
                PlatformCaeOutcome.Authorized => new PlatformCaeRequestResult(
                    PlatformCaeOutcome.Authorized,
                    "12345678901234",
                    new DateOnly(2026, 11, 16),
                    ResultCode ?? "A",
                    null),
                PlatformCaeOutcome.Rejected => new PlatformCaeRequestResult(
                    PlatformCaeOutcome.Rejected,
                    null,
                    null,
                    ResultCode ?? "R",
                    "rejected"),
                _ => new PlatformCaeRequestResult(
                    PlatformCaeOutcome.Unknown,
                    null,
                    null,
                    ResultCode ?? "UNKNOWN",
                    "timeout"),
            };
        }

        public Task<PlatformComprobanteConsultResult?> ConsultComprobanteAsync(
            string issuerCuit,
            int ptoVta,
            int cbteTipo,
            long cbteNro,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<PlatformComprobanteConsultResult?>(null);

        public Task WaitUntilRequestStartedAsync(TimeSpan timeout) =>
            _requestStarted.Task.WaitAsync(timeout);

        public void ReleaseBlockedRequests() => _release.TrySetResult();
    }
}
