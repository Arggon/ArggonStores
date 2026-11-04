using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Billing.Constancia;

public class SubscriptionConstanciaTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid SubId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid CancelId = Guid.Parse("99999999-8888-7777-6666-555555555555");

    [Theory]
    [InlineData(SubscriptionCancelReasons.Baja)]
    [InlineData(SubscriptionCancelReasons.Arrepentimiento)]
    public void Create_SetsDueByAtPlus72h_AndPendingChannel(string kind)
    {
        var requested = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        var body = renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = "BAJA-TEST-1",
            StoreName = "Test Store",
            StoreId = StoreId,
            Kind = kind,
            RequestedAtUtc = requested,
            DecidedAtUtc = requested,
        });

        var row = SubscriptionConstancia.Create(
            StoreId,
            SubId,
            CancelId,
            kind,
            "BAJA-TEST-1",
            requested,
            body,
            renderer.TemplateKey,
            requested);

        Assert.Equal(requested.AddHours(72), row.DueByAt);
        Assert.Equal(SubscriptionConstancia.ChannelPending, row.Channel);
        Assert.Equal(SubscriptionConstancia.DeliveryStatusPending, row.DeliveryStatus);
        Assert.Equal(kind, row.Kind);
        Assert.Equal("BAJA-TEST-1", row.TramiteId);
        Assert.Equal(renderer.TemplateKey, row.TemplateKey);
        Assert.Contains("templateKey=", body);
        Assert.Contains("tramiteId=BAJA-TEST-1", body);
        Assert.DoesNotContain("Ley 24.240", body); // no invented legal copy
    }

    [Fact]
    public void Create_RejectsUnknownKind()
    {
        var now = DateTime.UtcNow;
        Assert.Throws<DomainValidationException>(() =>
            SubscriptionConstancia.Create(
                StoreId, SubId, CancelId, "Admin", "T-1", now, "body", "k", now));
    }

    [Fact]
    public void PlaceholderRenderer_EmitsOnlyKeysAndPlaceholders()
    {
        var model = new ConstanciaTemplateModel
        {
            TramiteId = "ARR-42",
            StoreName = "Test Store",
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Arrepentimiento,
            RequestedAtUtc = DateTime.Parse("2026-11-01T10:00:00Z").ToUniversalTime(),
            DecidedAtUtc = DateTime.Parse("2026-11-01T10:05:00Z").ToUniversalTime(),
        };
        var text = new PlaceholderConstanciaTemplateRenderer().Render(model);
        Assert.Contains("kind=Arrepentimiento", text);
        Assert.Contains("hasDeliveryChannel=False", text);
        Assert.Contains("channelLabel=", text);
        Assert.Contains(StoreId.ToString("D"), text);
        Assert.DoesNotContain("constancia fehaciente", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domicilio", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MarkDelivered_SetsChannelEmailAndDelivered_AndIsIdempotent()
    {
        var requested = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        var body = renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = "BAJA-DELIVERED-1",
            StoreName = "Test Store",
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
            RequestedAtUtc = requested,
            DecidedAtUtc = requested,
            HasDeliveryChannel = true,
            ChannelLabel = SubscriptionConstancia.ChannelEmail,
            MaskedEmail = "t***@e***.com",
        });
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-DELIVERED-1",
            requested, body, renderer.TemplateKey, requested);

        var deliveredAt = requested.AddHours(1);
        row.MarkDelivered(body + "\nupdated", LegalConstanciaTemplateRenderer.LegalTemplateKey, deliveredAt);
        Assert.Equal(SubscriptionConstancia.ChannelEmail, row.Channel);
        Assert.Equal(SubscriptionConstancia.DeliveryStatusDelivered, row.DeliveryStatus);
        Assert.Equal(deliveredAt, row.DeliveredAt);
        Assert.Equal(LegalConstanciaTemplateRenderer.LegalTemplateKey, row.TemplateKey);

        // Idempotent: second call does not throw or change DeliveredAt.
        row.MarkDelivered("ignored", "ignored", deliveredAt.AddHours(1));
        Assert.Equal(deliveredAt, row.DeliveredAt);
        Assert.Equal(LegalConstanciaTemplateRenderer.LegalTemplateKey, row.TemplateKey);
    }

    [Fact]
    public void MarkDeliveryUnknown_SetsUnknown_AndDoesNotBecomeDelivered()
    {
        var requested = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        var body = renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = "BAJA-UNK-1",
            StoreName = "Test Store",
            StoreId = StoreId,
            Kind = SubscriptionCancelReasons.Baja,
            RequestedAtUtc = requested,
            DecidedAtUtc = requested,
        });
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-UNK-1",
            requested, body, renderer.TemplateKey, requested);

        var at = requested.AddMinutes(30);
        row.MarkDeliveryUnknown(at);
        Assert.Equal(SubscriptionConstancia.DeliveryStatusUnknown, row.DeliveryStatus);
        Assert.Equal(SubscriptionConstancia.ChannelEmail, row.Channel);
        Assert.Equal(at, row.DeliveredAt);
    }
}
