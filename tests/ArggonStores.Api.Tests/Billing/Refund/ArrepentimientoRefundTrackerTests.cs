using ArggonStores.Api.Options;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using System.Diagnostics.Metrics;
using ArggonStores.Tests.Billing.Sandbox;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Refund;

public sealed class ArrepentimientoRefundTrackerTests
{
    [Fact]
    public async Task Sweep_WhenFlagOff_IsNoOp()
    {
        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        var sut = CreateSut(attempts.Object, flagOn: false, new FakePlatformMercadoPagoClient(), new FakeTime(DateTime.UtcNow));
        Assert.Equal(0, await sut.SweepAsync());
        attempts.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Sweep_SettlesCharge_AppendsDecidedConstancia_ClearsRefundPending()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var cancelId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(
            storeId, subId, Guid.NewGuid(), 15000m, "pay-sandbox-9", now, refundPending: true);

        var template = new LegalConstanciaTemplateRenderer();
        var prior = CreatePendingConstancia(template, storeId, subId, cancelId, now);
        var fakeMp = new FakePlatformMercadoPagoClient { NextRefundOutcome = PlatformRefundOutcome.Succeeded };

        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        SetupPendingBatch(attempts, charge);
        attempts.Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionChargeRefundAttempt?)null);
        SubscriptionChargeRefundAttempt? added = null;
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionChargeRefundAttempt, CancellationToken>((a, _) => added = a)
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var (constancias, appended) = SetupConstancias(prior, cancelId);
        var view = new Mock<IConstanciaViewDelivery>(MockBehavior.Strict);
        view.Setup(v => v.MarkAvailableAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var sut = CreateTracker(attempts.Object, fakeMp, constancias.Object, view.Object, template, now, flagOn: true);
        Assert.Equal(1, await sut.SweepAsync());
        Assert.False(charge.RefundPending);
        Assert.True(charge.NcPending);
        Assert.NotNull(added);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Succeeded, added!.Status);
        Assert.Equal(1, fakeMp.RefundPaymentCalls);
        Assert.NotNull(appended.Value);
        Assert.Equal(2, appended.Value!.Version);
        Assert.Contains("quedó asentada el", appended.Value.ContentBody, StringComparison.Ordinal);
        view.Verify(v => v.MarkAvailableAsync(appended.Value, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Sweep_TwoCharges_DecidedConstanciaOnlyAfterAllSettled()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var cancelId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge1 = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 10000m, "pay-1", now, refundPending: true);
        var charge2 = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 5000m, "pay-2", now, refundPending: true);
        // Ensure charge1.Id < charge2.Id for stable keyset order when both returned
        if (charge1.Id.CompareTo(charge2.Id) > 0)
            (charge1, charge2) = (charge2, charge1);

        var template = new LegalConstanciaTemplateRenderer();
        var prior = CreatePendingConstancia(template, storeId, subId, cancelId, now);
        var fakeMp = new FakePlatformMercadoPagoClient { NextRefundOutcome = PlatformRefundOutcome.Succeeded };

        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        var listCalls = 0;
        attempts.Setup(a => a.ListRefundPendingChargesAsync(It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                listCalls++;
                // First sweep pass: both still pending in one batch (size < 50 → one list call).
                // After settle, RefundPending cleared on entities; second sweep would be empty —
                // but we run one SweepAsync that lists once with both.
                return (IReadOnlyList<SubscriptionCharge>)new List<SubscriptionCharge> { charge1, charge2 };
            });
        attempts.Setup(a => a.FindByChargeIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionChargeRefundAttempt?)null);
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        // After charge1 settles, charge2 still RefundPending → wait.
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, charge1.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => charge2.RefundPending);
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, charge2.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => charge1.RefundPending);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var (constancias, appended) = SetupConstancias(prior, cancelId);
        var view = new Mock<IConstanciaViewDelivery>(MockBehavior.Loose);
        view.Setup(v => v.MarkAvailableAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Problem: List always returns both charges even after cleared — fix mock to filter RefundPending
        attempts.Reset();
        attempts.Setup(a => a.ListRefundPendingChargesAsync(It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid? after, int take, CancellationToken _) =>
            {
                var q = new[] { charge1, charge2 }.Where(c => c.RefundPending).OrderBy(c => c.Id).AsEnumerable();
                if (after is { } a)
                    q = q.Where(c => c.Id.CompareTo(a) > 0);
                return (IReadOnlyList<SubscriptionCharge>)q.Take(take).ToList();
            });
        attempts.Setup(a => a.FindByChargeIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionChargeRefundAttempt?)null);
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, charge1.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => charge2.RefundPending);
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, charge2.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => charge1.RefundPending);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var sut = CreateTracker(attempts.Object, fakeMp, constancias.Object, view.Object, template, now, flagOn: true);
        await sut.SweepAsync();

        Assert.False(charge1.RefundPending);
        Assert.False(charge2.RefundPending);
        Assert.Equal(2, fakeMp.RefundPaymentCalls);
        Assert.NotNull(appended.Value);
        Assert.Equal(2, appended.Value!.Version);
        // Only one decided constancia insert
        constancias.Verify(c => c.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Sweep_Failed_KeepsRefundPending_AndRetries()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 15000m, "pay-f", now, refundPending: true);
        var fakeMp = new FakePlatformMercadoPagoClient { NextRefundOutcome = PlatformRefundOutcome.Failed };
        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        SetupPendingBatch(attempts, charge);
        SubscriptionChargeRefundAttempt? attempt = null;
        attempts.Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => attempt);
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionChargeRefundAttempt, CancellationToken>((a, _) => attempt = a)
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var sut = CreateTracker(attempts.Object, fakeMp, Mock.Of<ISubscriptionConstanciaRepository>(),
            Mock.Of<IConstanciaViewDelivery>(), new LegalConstanciaTemplateRenderer(), now, flagOn: true);
        await sut.SweepAsync();
        Assert.True(charge.RefundPending);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Failed, attempt!.Status);
        Assert.Equal(1, attempt.FailureCount);

        fakeMp.NextRefundOutcome = PlatformRefundOutcome.Succeeded;
        // Clear idempotency cache so retry can succeed with same key in fake — fake collapses by key.
        // Use a new fake for second sweep.
        var fakeMp2 = new FakePlatformMercadoPagoClient { NextRefundOutcome = PlatformRefundOutcome.Succeeded };
        var template = new LegalConstanciaTemplateRenderer();
        var prior = CreatePendingConstancia(template, storeId, subId, Guid.NewGuid(), now);
        var (constancias, _) = SetupConstancias(prior, prior.CancellationRequestId);
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var sut2 = CreateTracker(attempts.Object, fakeMp2, constancias.Object,
            Mock.Of<IConstanciaViewDelivery>(_ => _.MarkAvailableAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()) == Task.CompletedTask),
            template, now, flagOn: true);
        await sut2.SweepAsync();
        Assert.False(charge.RefundPending);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Succeeded, attempt.Status);
        Assert.Equal(1, fakeMp2.RefundPaymentCalls);
    }

    [Fact]
    public async Task Sweep_Unknown_KeepsRefundPending_AndRetriesSameKey()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 15000m, "pay-u", now, refundPending: true);
        var fakeMp = new FakePlatformMercadoPagoClient { NextRefundOutcome = PlatformRefundOutcome.Unknown };
        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        SetupPendingBatch(attempts, charge);
        SubscriptionChargeRefundAttempt? attempt = null;
        attempts.Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => attempt);
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionChargeRefundAttempt, CancellationToken>((a, _) => attempt = a)
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var sut = CreateTracker(attempts.Object, fakeMp, Mock.Of<ISubscriptionConstanciaRepository>(),
            Mock.Of<IConstanciaViewDelivery>(), new LegalConstanciaTemplateRenderer(), now, flagOn: true);
        await sut.SweepAsync();
        Assert.True(charge.RefundPending);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Unknown, attempt!.Status);
        Assert.Equal(0, attempt.FailureCount);
        Assert.Null(attempt.MpRefundId);
        var key = attempt.IdempotencyKey;
        Assert.Equal(key, fakeMp.RefundIdempotencyKeys[0]);
    }

    [Fact]
    public async Task Sweep_UnknownOnOneCharge_ContinuesAndSettlesTheOther()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var chargeUnknown = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 15000m, "pay-unknown", now, refundPending: true);
        var chargeOk = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 8000m, "pay-ok", now, refundPending: true);

        var fakeMp = new FakePlatformMercadoPagoClient();
        fakeMp.RefundOutcomeByPaymentId["pay-unknown"] = PlatformRefundOutcome.Unknown;
        fakeMp.RefundOutcomeByPaymentId["pay-ok"] = PlatformRefundOutcome.Succeeded;

        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        attempts.Setup(a => a.ListRefundPendingChargesAsync(It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid? after, int take, CancellationToken _) =>
            {
                var q = new[] { chargeUnknown, chargeOk }.Where(c => c.RefundPending).OrderBy(c => c.Id).AsEnumerable();
                if (after is { } cursor)
                    q = q.Where(c => c.Id.CompareTo(cursor) > 0);
                return (IReadOnlyList<SubscriptionCharge>)q.Take(take).ToList();
            });
        var byCharge = new Dictionary<Guid, SubscriptionChargeRefundAttempt>();
        attempts.Setup(a => a.FindByChargeIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => byCharge.GetValueOrDefault(id));
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionChargeRefundAttempt, CancellationToken>((a, _) => byCharge[a.SubscriptionChargeId] = a)
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid chargeId, CancellationToken _) =>
                new[] { chargeUnknown, chargeOk }.Any(c => c.Id != chargeId && c.RefundPending));
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var sut = CreateTracker(attempts.Object, fakeMp, Mock.Of<ISubscriptionConstanciaRepository>(),
            Mock.Of<IConstanciaViewDelivery>(), new LegalConstanciaTemplateRenderer(), now, flagOn: true);
        await sut.SweepAsync();

        Assert.True(chargeUnknown.RefundPending);
        Assert.False(chargeOk.RefundPending);
        Assert.Equal(2, fakeMp.RefundPaymentCalls);
        var unknownAttempt = byCharge[chargeUnknown.Id];
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Unknown, unknownAttempt.Status);
        Assert.Equal(0, unknownAttempt.FailureCount);
        Assert.Null(unknownAttempt.MpRefundId);
        var okAttempt = byCharge[chargeOk.Id];
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Succeeded, okAttempt.Status);
    }

    [Fact]
    public async Task Sweep_PartialPriorRefund_Fails_KeepsPending()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 15000m, "pay-partial", now, refundPending: true);
        var fakeMp = new FakePlatformMercadoPagoClient();
        fakeMp.PriorRefundedTotalByPaymentId["pay-partial"] = 5000m;
        fakeMp.NextRefundOutcome = PlatformRefundOutcome.AlreadyRefunded;

        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        SetupPendingBatch(attempts, charge);
        SubscriptionChargeRefundAttempt? attempt = null;
        attempts.Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => attempt);
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionChargeRefundAttempt, CancellationToken>((a, _) => attempt = a)
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var sut = CreateTracker(attempts.Object, fakeMp, Mock.Of<ISubscriptionConstanciaRepository>(),
            Mock.Of<IConstanciaViewDelivery>(), new LegalConstanciaTemplateRenderer(), now, flagOn: true);
        await sut.SweepAsync();
        Assert.True(charge.RefundPending);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Failed, attempt!.Status);
        Assert.Equal("partial-prior-refund", attempt.ErrorCode);
    }

    [Fact]
    public async Task Sweep_NoPriorConstancia_ClearsPending_AndWarns()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 15000m, "pay-nc", now, refundPending: true);
        var fakeMp = new FakePlatformMercadoPagoClient { NextRefundOutcome = PlatformRefundOutcome.Succeeded };
        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        SetupPendingBatch(attempts, charge);
        attempts.Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionChargeRefundAttempt?)null);
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var constancias = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Strict);
        constancias.Setup(c => c.FindLatestArrepentimientoForSubscriptionAsync(subId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstancia?)null);

        var sut = CreateTracker(attempts.Object, fakeMp, constancias.Object,
            Mock.Of<IConstanciaViewDelivery>(), new LegalConstanciaTemplateRenderer(), now, flagOn: true);
        await sut.SweepAsync();
        Assert.False(charge.RefundPending);
        Assert.True(charge.NcPending);
        constancias.Verify(c => c.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Sweep_SameIdempotencyKey_DoesNotDoubleRefund()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 15000m, "pay-sandbox-9", now, refundPending: true);
        var existing = SubscriptionChargeRefundAttempt.CreatePending(
            storeId, charge.Id, charge.ProviderPaymentId!, charge.AmountArs, now.AddMinutes(-5));
        existing.MarkRequested(now.AddMinutes(-4));
        existing.MarkSucceeded("ref-already", now.AddMinutes(-3));

        var fakeMp = new FakePlatformMercadoPagoClient();
        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        SetupPendingBatch(attempts, charge);
        attempts.Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, charge.Id, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var template = new LegalConstanciaTemplateRenderer();
        var prior = CreatePendingConstancia(template, storeId, subId, Guid.NewGuid(), now);
        var (constancias, _) = SetupConstancias(prior, prior.CancellationRequestId);
        var sut = CreateTracker(attempts.Object, fakeMp, constancias.Object,
            Mock.Of<IConstanciaViewDelivery>(_ => _.MarkAvailableAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()) == Task.CompletedTask),
            template, now, flagOn: true);
        await sut.SweepAsync();
        Assert.Equal(0, fakeMp.RefundPaymentCalls);
        Assert.False(charge.RefundPending);
    }

    [Fact]
    public void BillingOptions_AutoRefundRequiresConstanciaView()
    {
        var v = new BillingOptionsValidator();
        var fail = v.Validate(null, new BillingOptions { ArrepentimientoAutoRefundEnabled = true, ConstanciaViewEnabled = false });
        Assert.True(fail.Failed);
        var ok = v.Validate(null, new BillingOptions { ArrepentimientoAutoRefundEnabled = true, ConstanciaViewEnabled = true });
        Assert.True(ok.Succeeded);
    }

    [Fact]
    public async Task Sweep_UnknownStatus_LogsError_IncrementsMeter_KeepsRefundPending_NoCreditNote()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 15000m, "pay-u-status", now, refundPending: true);
        var fakeMp = new FakePlatformMercadoPagoClient
        {
            NextRefundOutcome = PlatformRefundOutcome.Unknown,
            NextRefundErrorCode = "mp-list-refunds-unknown-status",
        };
        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        SetupPendingBatch(attempts, charge);
        SubscriptionChargeRefundAttempt? attempt = null;
        attempts.Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => attempt);
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionChargeRefundAttempt, CancellationToken>((a, _) => attempt = a)
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var constancias = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Loose);
        constancias.Setup(c => c.FindLatestArrepentimientoForSubscriptionAsync(subId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionConstancia?)null);
        var logger = new CapturingLogger<ArrepentimientoRefundTracker>();
        long unknownAdds = 0;
        using var listener = ListenTo("billing.arrep_refund.unknown", v => unknownAdds += v);

        var sut = CreateTracker(attempts.Object, fakeMp, constancias.Object,
            Mock.Of<IConstanciaViewDelivery>(), new LegalConstanciaTemplateRenderer(), now, flagOn: true, logger: logger);
        await sut.SweepAsync();

        Assert.True(charge.RefundPending);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Unknown, attempt!.Status);
        Assert.Equal(0, attempt.FailureCount);
        Assert.Contains(logger.Entries, e =>
            e.Level == LogLevel.Error
            && e.Message.Contains("unknown or missing MP status", StringComparison.Ordinal));
        Assert.True(unknownAdds >= 1);
        constancias.Verify(c => c.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Sweep_AlreadyRefunded_SettlesCharge_AppendsDecidedConstancia()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var cancelId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-05T18:00:00Z").ToUniversalTime();
        var charge = SubscriptionCharge.CreateApproved(
            storeId, subId, Guid.NewGuid(), 15000m, "pay-already", now, refundPending: true);

        var template = new LegalConstanciaTemplateRenderer();
        var prior = CreatePendingConstancia(template, storeId, subId, cancelId, now);
        var fakeMp = new FakePlatformMercadoPagoClient { NextRefundOutcome = PlatformRefundOutcome.AlreadyRefunded };

        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        SetupPendingBatch(attempts, charge);
        attempts.Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SubscriptionChargeRefundAttempt?)null);
        SubscriptionChargeRefundAttempt? added = null;
        attempts.Setup(a => a.AddOrGetByIdempotencyKeyAsync(It.IsAny<SubscriptionChargeRefundAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionChargeRefundAttempt, CancellationToken>((a, _) => added = a)
            .ReturnsAsync((SubscriptionChargeRefundAttempt a, CancellationToken _) => a);
        attempts.Setup(a => a.HasOtherRefundPendingAsync(subId, charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var (constancias, appended) = SetupConstancias(prior, cancelId);
        var view = new Mock<IConstanciaViewDelivery>(MockBehavior.Strict);
        view.Setup(v => v.MarkAvailableAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var sut = CreateTracker(attempts.Object, fakeMp, constancias.Object, view.Object, template, now, flagOn: true);
        Assert.Equal(1, await sut.SweepAsync());
        Assert.False(charge.RefundPending);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Succeeded, added!.Status);
        Assert.NotNull(appended.Value);
        Assert.Equal(2, appended.Value!.Version);
    }

    [Fact]
    public async Task Sweep_InFlightUnknownPastLimit_RaisesOpsAlert_KeepsRefundPending()
    {
        var storeId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var now = DateTime.Parse("2026-11-10T18:00:00Z").ToUniversalTime();
        var requestedAt = now.AddHours(-169);
        var charge = SubscriptionCharge.CreateApproved(storeId, subId, Guid.NewGuid(), 15000m, "pay-stale", requestedAt, refundPending: true);
        var existing = SubscriptionChargeRefundAttempt.CreatePending(
            storeId, charge.Id, charge.ProviderPaymentId!, charge.AmountArs, requestedAt);
        existing.MarkRequested(requestedAt);
        existing.MarkUnknown(PlatformRefundAmountGuard.InFlightUnknownErrorCode, requestedAt);

        var fakeMp = new FakePlatformMercadoPagoClient
        {
            NextRefundOutcome = PlatformRefundOutcome.Unknown,
            NextRefundErrorCode = PlatformRefundAmountGuard.InFlightUnknownErrorCode,
        };
        var attempts = new Mock<ISubscriptionChargeRefundAttemptRepository>(MockBehavior.Strict);
        SetupPendingBatch(attempts, charge);
        attempts.Setup(a => a.FindByChargeIdAsync(charge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);
        attempts.Setup(a => a.ListOverdueAsync(It.IsAny<DateTime>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionChargeRefundAttempt>());

        var constancias = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Loose);
        var logger = new CapturingLogger<ArrepentimientoRefundTracker>();
        long staleAdds = 0;
        using var listener = ListenTo("billing.arrep_refund.in_flight_stale", v => staleAdds += v);

        var sut = CreateTracker(attempts.Object, fakeMp, constancias.Object,
            Mock.Of<IConstanciaViewDelivery>(), new LegalConstanciaTemplateRenderer(), now, flagOn: true, logger: logger);
        await sut.SweepAsync();

        Assert.True(charge.RefundPending);
        Assert.Equal(SubscriptionChargeRefundAttemptStatus.Unknown, existing.Status);
        Assert.Equal(0, existing.FailureCount);
        Assert.Equal(1, fakeMp.RefundPaymentCalls);
        Assert.Contains(logger.Entries, e =>
            e.Level == LogLevel.Warning
            && e.Message.Contains("ops alert", StringComparison.Ordinal)
            && e.Message.Contains("in-flight", StringComparison.Ordinal));
        Assert.True(staleAdds >= 1);
        constancias.Verify(c => c.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(15000, 0, 15000, PlatformRefundOutcome.Unknown)]
    [InlineData(15000, 4000, 11000, PlatformRefundOutcome.Unknown)]
    [InlineData(15000, 15000, 0, PlatformRefundOutcome.AlreadyRefunded)]
    [InlineData(15000, 0, 4000, null)]
    public void ClassifyExistingRefundTotal_ApprovedVsInFlight(
        decimal charge, decimal approved, decimal inFlight, PlatformRefundOutcome? expected)
    {
        Assert.Equal(
            expected,
            PlatformRefundAmountGuard.ClassifyExistingRefundTotal(charge, approved, inFlight));
    }

    [Fact]
    public void BillingOptions_InFlightUnknownHours_MustBeInRange()
    {
        var v = new BillingOptionsValidator();
        var tooLow = v.Validate(null, new BillingOptions { ArrepentimientoRefundInFlightUnknownHours = 0 });
        Assert.True(tooLow.Failed);
        var tooHigh = v.Validate(null, new BillingOptions { ArrepentimientoRefundInFlightUnknownHours = 721 });
        Assert.True(tooHigh.Failed);
        var ok = v.Validate(null, new BillingOptions { ArrepentimientoRefundInFlightUnknownHours = 168 });
        Assert.True(ok.Succeeded);
    }

    [Theory]
    [InlineData(15000, 15000, PlatformRefundOutcome.AlreadyRefunded)]
    [InlineData(15000, 5000, PlatformRefundOutcome.Failed)]
    [InlineData(15000, 0, null)]
    public void ClassifyExistingRefundTotal_MatchesFinanceN3(decimal charge, decimal prior, PlatformRefundOutcome? expected)
    {
        Assert.Equal(expected, PlatformRefundAmountGuard.ClassifyExistingRefundTotal(charge, prior));
    }

    [Theory]
    [InlineData(15000, 0)]
    [InlineData(15000, -1)]
    public void ClassifyExistingRefundTotal_NonEmptyNonPositiveTotal_ReturnsUnknown(decimal charge, decimal prior)
    {
        Assert.Equal(
            PlatformRefundOutcome.Unknown,
            PlatformRefundAmountGuard.ClassifyExistingRefundTotal(charge, prior, hasCountedRefunds: true));
        Assert.Null(PlatformRefundAmountGuard.ClassifyExistingRefundTotal(charge, prior, hasCountedRefunds: false));
    }

    private static void SetupPendingBatch(Mock<ISubscriptionChargeRefundAttemptRepository> attempts, SubscriptionCharge charge)
    {
        attempts.Setup(a => a.ListRefundPendingChargesAsync(It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<SubscriptionCharge>)new List<SubscriptionCharge> { charge });
    }

    private static (Mock<ISubscriptionConstanciaRepository> mock, StrongBox<SubscriptionConstancia?> appended)
        SetupConstancias(SubscriptionConstancia prior, Guid cancelId)
    {
        var appended = new StrongBox<SubscriptionConstancia?>(null);
        var constancias = new Mock<ISubscriptionConstanciaRepository>(MockBehavior.Strict);
        constancias.Setup(c => c.FindLatestArrepentimientoForSubscriptionAsync(prior.StoreSubscriptionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(prior);
        constancias.Setup(c => c.GetMaxVersionForCancellationRequestAsync(cancelId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        constancias.Setup(c => c.AddAsync(It.IsAny<SubscriptionConstancia>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionConstancia, CancellationToken>((c, _) => appended.Value = c)
            .Returns(Task.CompletedTask);
        return (constancias, appended);
    }

    private static SubscriptionConstancia CreatePendingConstancia(
        LegalConstanciaTemplateRenderer template, Guid storeId, Guid subId, Guid cancelId, DateTime now)
    {
        var body = template.Render(new ConstanciaTemplateModel
        {
            TramiteId = "ARREP-TEST-1",
            StoreId = storeId,
            StoreName = "Tienda",
            Kind = SubscriptionCancelReasons.Arrepentimiento,
            RequestedAtUtc = now.AddHours(-1),
            IssuedAtUtc = now.AddHours(-1),
            KindIsArrepentimiento = true,
            IsRefundDecided = false,
        });
        return SubscriptionConstancia.Create(
            storeId, subId, cancelId,
            SubscriptionCancelReasons.Arrepentimiento,
            "ARREP-TEST-1",
            requestedAtUtc: now.AddHours(-1),
            contentBody: body,
            templateKey: ConstanciaTemplateKeys.Art10TerV1,
            createdAtUtc: now.AddHours(-1),
            version: 1);
    }

    private static ArrepentimientoRefundTracker CreateSut(
        ISubscriptionChargeRefundAttemptRepository attempts,
        bool flagOn,
        FakePlatformMercadoPagoClient mp,
        TimeProvider time) =>
        CreateTracker(attempts, mp, Mock.Of<ISubscriptionConstanciaRepository>(), Mock.Of<IConstanciaViewDelivery>(),
            new LegalConstanciaTemplateRenderer(), time.GetUtcNow().UtcDateTime, flagOn);

    private static MeterListener ListenTo(string instrumentName, Action<long> onValue)
    {
        var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == "ArggonStores.Billing.ArrepentimientoRefund"
                && instrument.Name == instrumentName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, measurement, _, _) =>
        {
            if (instrument.Name == instrumentName)
                onValue(measurement);
        });
        listener.Start();
        return listener;
    }

    private static ArrepentimientoRefundTracker CreateTracker(
        ISubscriptionChargeRefundAttemptRepository attempts,
        FakePlatformMercadoPagoClient mp,
        ISubscriptionConstanciaRepository constancias,
        IConstanciaViewDelivery view,
        LegalConstanciaTemplateRenderer template,
        DateTime now,
        bool flagOn,
        ILogger<ArrepentimientoRefundTracker>? logger = null,
        int? inFlightUnknownHours = null)
    {
        var uow = new Mock<IUnitOfWork>(MockBehavior.Loose);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return new ArrepentimientoRefundTracker(
            Options.Create(new BillingOptions
            {
                ArrepentimientoAutoRefundEnabled = flagOn,
                ConstanciaViewEnabled = true,
                ArrepentimientoRefundMaxFailures = 12,
                ArrepentimientoRefundInFlightUnknownHours = inFlightUnknownHours ?? 168,
            }),
            attempts,
            mp,
            constancias,
            template,
            view,
            Mock.Of<IStoreRepository>(),
            uow.Object,
            new FakeTenant(),
            new FakeTime(now),
            logger ?? NullLogger<ArrepentimientoRefundTracker>.Instance);
    }

    private sealed class StrongBox<T>(T value)
    {
        public T Value { get; set; } = value;
    }

    private sealed class FakeTenant : ITenantContext
    {
        private Guid? _storeId;
        private bool _platform;
        public bool HasStore => _storeId is not null && !_platform;
        public bool IsPlatform => _platform;
        public Guid StoreId => _storeId ?? throw new InvalidOperationException("no store");
        public IDisposable RunAs(Guid storeId, string reason)
        {
            var prevStore = _storeId;
            var prevPlatform = _platform;
            _storeId = storeId;
            _platform = false;
            return new Restore(this, prevStore, prevPlatform);
        }
        public IDisposable RunAsPlatform(string reason)
        {
            var prevStore = _storeId;
            var prevPlatform = _platform;
            _storeId = null;
            _platform = true;
            return new Restore(this, prevStore, prevPlatform);
        }
        private sealed class Restore(FakeTenant owner, Guid? store, bool platform) : IDisposable
        {
            public void Dispose()
            {
                owner._storeId = store;
                owner._platform = platform;
            }
        }
    }

    private sealed class FakeTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }
}
