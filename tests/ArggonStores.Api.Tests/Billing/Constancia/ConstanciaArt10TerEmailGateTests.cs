using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.Billing.Constancia;

public class ConstanciaArt10TerEmailGateTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid SubId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid CancelId = Guid.Parse("99999999-8888-7777-6666-555555555555");
    private static readonly Guid PlanId = SubscriptionPlan.SeedIds.B0;

    private static SubscriptionConstancia NewRow(
        string kind,
        DateTime requested,
        DateTime? decided,
        DateTime? effective = null)
    {
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        var body = renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = "GATE-1",
            StoreId = StoreId,
            StoreName = "Tienda",
            Kind = kind,
            RequestedAtUtc = requested,

            IssuedAtUtc = requested,
            DecidedAtUtc = decided,
            EffectiveAtUtc = effective ?? decided,
            IsRefundDecided = true,
        });
        return SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, kind, "GATE-1",
            requested, body, renderer.TemplateKey, requested,
            decidedAtUtc: decided,
            effectiveAtUtc: effective);
    }

    [Fact]
    public void IsRefundDecided_Baja_AlwaysTrue()
    {
        var charge = SubscriptionCharge.CreateApproved(
            StoreId, SubId, PlanId, 100m, "pay-1", DateTime.UtcNow, refundPending: true);
        Assert.True(ConstanciaArt10TerEmailGate.IsRefundDecided(
            SubscriptionCancelReasons.Baja, new[] { charge }));
    }

    [Fact]
    public void IsRefundDecided_Arrepentimiento_FalseWhileAnyRefundPending()
    {
        var charge = SubscriptionCharge.CreateApproved(
            StoreId, SubId, PlanId, 100m, "pay-1", DateTime.UtcNow, refundPending: true);
        Assert.False(ConstanciaArt10TerEmailGate.IsRefundDecided(
            SubscriptionCancelReasons.Arrepentimiento, new[] { charge }));
    }

    [Fact]
    public void IsRefundDecided_Arrepentimiento_TrueWhenNoRefundPending()
    {
        var charge = SubscriptionCharge.CreateApproved(
            StoreId, SubId, PlanId, 100m, "pay-1", DateTime.UtcNow, refundPending: false);
        Assert.True(ConstanciaArt10TerEmailGate.IsRefundDecided(
            SubscriptionCancelReasons.Arrepentimiento, new[] { charge }));
        Assert.True(ConstanciaArt10TerEmailGate.IsRefundDecided(
            SubscriptionCancelReasons.Arrepentimiento, Array.Empty<SubscriptionCharge>()));
    }

    [Fact]
    public void IsReady_BajaWithDecision_IsTrue()
    {
        var now = DateTime.Parse("2026-11-04T12:00:00Z").ToUniversalTime();
        var row = NewRow(SubscriptionCancelReasons.Baja, now, decided: now, effective: now);
        Assert.True(ConstanciaArt10TerEmailGate.IsReady(row, isRefundDecided: true, out var reason));
        Assert.Equal(string.Empty, reason);
    }

    [Fact]
    public void IsReady_WhenRefundNotDecided_IsFalse_RegardlessOfStoredDates()
    {
        // Stored DecidedAt may equal RequestedAt under #1181 fill — must not drive readiness.
        var now = DateTime.Parse("2026-11-04T12:00:00Z").ToUniversalTime();
        var row = NewRow(SubscriptionCancelReasons.Arrepentimiento, now, decided: now, effective: now);
        Assert.False(ConstanciaArt10TerEmailGate.IsReady(row, isRefundDecided: false, out var reason));
        Assert.Equal(ConstanciaArt10TerEmailGate.BlockReasonArrepentimientoDecisionPending, reason);
    }

    [Fact]
    public void IsReady_WhenRefundDecided_AllowsEvenIfDecidedAtEqualsRequestedAt()
    {
        var now = DateTime.Parse("2026-11-04T12:00:00Z").ToUniversalTime();
        var row = NewRow(SubscriptionCancelReasons.Arrepentimiento, now, decided: now, effective: now);
        Assert.True(ConstanciaArt10TerEmailGate.IsReady(row, isRefundDecided: true, out var reason));
        Assert.Equal(string.Empty, reason);
    }

    [Fact]
    public void IsReady_UndecidedRow_BlocksWithMissingTimestamps()
    {
        // #1184 blocker 7: pending rows store NULL, so readiness blocks on the timestamps even
        // when the refund side reports decided (e.g. a stale/incorrect caller).
        var now = DateTime.Parse("2026-11-04T12:00:00Z").ToUniversalTime();
        var row = NewRow(SubscriptionCancelReasons.Arrepentimiento, now, decided: null);
        Assert.False(ConstanciaArt10TerEmailGate.IsReady(row, isRefundDecided: true, out var reason));
        Assert.Equal(ConstanciaArt10TerEmailGate.BlockReasonMissingDecisionTimestamps, reason);
    }

    [Fact]
    public void IsReady_ArrepentimientoWithDistinctDecision_IsTrue()
    {
        var requested = DateTime.Parse("2026-11-04T12:00:00Z").ToUniversalTime();
        var decided = requested.AddHours(6);
        var row = NewRow(SubscriptionCancelReasons.Arrepentimiento, requested, decided: decided, effective: decided);
        Assert.True(ConstanciaArt10TerEmailGate.IsReady(row, isRefundDecided: true, out var reason));
        Assert.Equal(string.Empty, reason);
    }
}
