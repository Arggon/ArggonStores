using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.Billing.Constancia;

public class ConstanciaArt10TerEmailGateTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid SubId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid CancelId = Guid.Parse("99999999-8888-7777-6666-555555555555");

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
            DecidedAtUtc = decided,
        });
        return SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, kind, "GATE-1",
            requested, body, renderer.TemplateKey, requested,
            decidedAtUtc: decided,
            effectiveAtUtc: effective);
    }

    [Fact]
    public void IsReady_BajaWithDecision_IsTrue()
    {
        var now = DateTime.Parse("2026-11-04T12:00:00Z").ToUniversalTime();
        var row = NewRow(SubscriptionCancelReasons.Baja, now, decided: now, effective: now);
        Assert.True(ConstanciaArt10TerEmailGate.IsReady(row, out var reason));
        Assert.Equal(string.Empty, reason);
    }

    [Fact]
    public void IsReady_ArrepentimientoWithNoDecisionYet_IsFalse()
    {
        // Cancel-time fill leaves DecidedAt == RequestedAt under #1181 NOT NULL.
        var now = DateTime.Parse("2026-11-04T12:00:00Z").ToUniversalTime();
        var row = NewRow(SubscriptionCancelReasons.Arrepentimiento, now, decided: null, effective: null);
        Assert.False(ConstanciaArt10TerEmailGate.IsReady(row, out var reason));
        Assert.Equal(ConstanciaArt10TerEmailGate.BlockReasonArrepentimientoDecisionPending, reason);
    }

    [Fact]
    public void IsReady_ArrepentimientoWithDistinctDecision_IsTrue()
    {
        var requested = DateTime.Parse("2026-11-04T12:00:00Z").ToUniversalTime();
        var decided = requested.AddHours(6);
        var row = NewRow(SubscriptionCancelReasons.Arrepentimiento, requested, decided: decided, effective: decided);
        Assert.True(ConstanciaArt10TerEmailGate.IsReady(row, out var reason));
        Assert.Equal(string.Empty, reason);
    }
}
