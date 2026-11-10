using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Billing.Constancia;

public class AcuseEmailComposerSecurityTests
{
    [Fact]
    public void Compose_StoreNameWithCrLfAndLineSeparator_DoesNotAddExtraLines()
    {
        var nasty = "Tienda\r\nInyectada\u2028Extra";
        var clean = "TiendaInyectadaExtra";
        var rendered = AcuseEmailComposer.Compose(
            kind: "baja",
            tramiteId: "BAJA-20261109-abcdef123456",
            storeName: nasty,
            requestedAtUtc: new DateTime(2026, 11, 9, 15, 0, 0, DateTimeKind.Utc),
            miSuscripcionUrl: "https://example.test/app/billing/subscription");
        var baseline = AcuseEmailComposer.Compose(
            kind: "baja",
            tramiteId: "BAJA-20261109-abcdef123456",
            storeName: clean,
            requestedAtUtc: new DateTime(2026, 11, 9, 15, 0, 0, DateTimeKind.Utc),
            miSuscripcionUrl: "https://example.test/app/billing/subscription");

        // Subject never embeds the store name and must stay a single header line.
        Assert.DoesNotContain('\r', rendered.Subject);
        Assert.DoesNotContain('\n', rendered.Subject);
        Assert.DoesNotContain('\u2028', rendered.Subject);
        Assert.Single(rendered.Subject.Split('\n'));

        // Body may have template newlines; store-name CR/LF/U+2028 must not add lines.
        Assert.DoesNotContain('\u2028', rendered.TextBody);
        Assert.Equal(
            baseline.TextBody.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Length,
            rendered.TextBody.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Length);
        Assert.Contains(StoreNameSanitizer.ForDocument(nasty), rendered.TextBody);
        Assert.Equal(clean, StoreNameSanitizer.ForDocument(nasty));
        Assert.Equal(baseline.TextBody, rendered.TextBody);
    }
}

public class AcuseEmailTemplatesBaseKeyTests
{
    [Theory]
    [InlineData("acuse:T1:Baja", "acuse:T1:Baja")]
    [InlineData("acuse:T1:Baja:retry-1", "acuse:T1:Baja")]
    [InlineData("acuse:T1:Baja:retry-12", "acuse:T1:Baja")]
    public void BaseKey_MatchesSqlRegexpReplaceSemantics(string key, string expected)
    {
        Assert.Equal(expected, AcuseEmailTemplates.BaseKey(key));
        var viaRegex = System.Text.RegularExpressions.Regex.Replace(key, ":retry-[0-9]+$", "");
        Assert.Equal(expected, viaRegex);
    }
}

public class ConstanciaArt10TerEmailGateLedgerTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid SubId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid CancelId = Guid.Parse("99999999-8888-7777-6666-555555555555");
    private static readonly Guid PlanId = SubscriptionPlan.SeedIds.B0;

    [Fact]
    public void IsReady_FromLedgerCharges_BlocksWhileRefundPending()
    {
        var now = DateTime.Parse("2026-11-09T12:00:00Z").ToUniversalTime();
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        var body = renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = "ARR-LEDGER-1",
            StoreId = StoreId,
            StoreName = "Tienda",
            Kind = SubscriptionCancelReasons.Arrepentimiento,
            RequestedAtUtc = now,
            IssuedAtUtc = now,
            DecidedAtUtc = now,
            EffectiveAtUtc = now,
            IsRefundDecided = true,
        });
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId,
            SubscriptionCancelReasons.Arrepentimiento, "ARR-LEDGER-1",
            now, body, renderer.TemplateKey, now,
            decidedAtUtc: now, effectiveAtUtc: now);

        var charge = SubscriptionCharge.CreateApproved(
            StoreId, SubId, PlanId, 1000m, "pay-1", now, refundPending: true);

        Assert.False(ConstanciaArt10TerEmailGate.IsReady(row, new[] { charge }, out var reason));
        Assert.Equal(ConstanciaArt10TerEmailGate.BlockReasonArrepentimientoDecisionPending, reason);

        var settled = SubscriptionCharge.CreateApproved(
            StoreId, SubId, PlanId, 1000m, "pay-2", now, refundPending: false);
        Assert.True(ConstanciaArt10TerEmailGate.IsReady(row, new[] { settled }, out _));
    }
}
