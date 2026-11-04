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

    private static string RenderBody(string kind, DateTime requested, string tramiteId = "BAJA-TEST-1")
    {
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        return renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = tramiteId,
            StoreName = "Test Store",
            StoreId = StoreId,
            Kind = kind,
            RequestedAtUtc = requested,
            DecidedAtUtc = requested,
            Channel = SubscriptionConstancia.ChannelPending,
        });
    }

    [Theory]
    [InlineData(SubscriptionCancelReasons.Baja)]
    [InlineData(SubscriptionCancelReasons.Arrepentimiento)]
    public void Create_SetsDueByAtPlus72h_AndPendingChannel(string kind)
    {
        var requested = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var body = RenderBody(kind, requested);
        var renderer = new PlaceholderConstanciaTemplateRenderer();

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
        Assert.Equal(requested, row.DecidedAt);
        Assert.Equal(requested, row.EffectiveAt);
        Assert.Null(row.SentAt);
        Assert.False(row.LegalHold);
        Assert.Equal(SubscriptionConstancia.ComputeDefaultRetainUntil(requested), row.RetainUntil);
        Assert.Contains("templateKey=", body);
        Assert.Contains("tramiteId=BAJA-TEST-1", body);
        Assert.DoesNotContain("Ley 24.240", body); // no invented legal copy
    }

    [Fact]
    public void Create_RetainUntil_UsesArtCalendarDate_Plus5Years()
    {
        // 2026-11-04 02:30 UTC = 2026-11-03 23:30 ART → ART date 2026-11-03 + 5y
        var created = DateTime.Parse("2026-11-04T02:30:00Z").ToUniversalTime();
        var body = RenderBody(SubscriptionCancelReasons.Baja, created);
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-ART",
            created, body, SubscriptionConstancia.PlaceholderTemplateKey, created);

        Assert.Equal(new DateOnly(2026, 11, 3), SubscriptionConstancia.ArtCalendarDate(created));
        Assert.Equal(new DateOnly(2031, 11, 3), row.RetainUntil);
    }

    [Fact]
    public void ExtendRetainUntilForFiscalYearEnd_OnlyMovesLater()
    {
        var created = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var body = RenderBody(SubscriptionCancelReasons.Baja, created);
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-FYE",
            created, body, SubscriptionConstancia.PlaceholderTemplateKey, created);
        var baseline = row.RetainUntil;

        row.ExtendRetainUntilForFiscalYearEnd(new DateOnly(2026, 12, 31)); // → 2036-12-31
        Assert.Equal(new DateOnly(2036, 12, 31), row.RetainUntil);
        Assert.True(row.RetainUntil > baseline);

        row.ExtendRetainUntil(new DateOnly(2030, 1, 1)); // earlier — no-op
        Assert.Equal(new DateOnly(2036, 12, 31), row.RetainUntil);
    }

    [Fact]
    public void LegalHold_SetAndClear()
    {
        var created = DateTime.UtcNow;
        var body = RenderBody(SubscriptionCancelReasons.Baja, created);
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-LH",
            created, body, SubscriptionConstancia.PlaceholderTemplateKey, created);

        Assert.False(row.LegalHold);
        row.SetLegalHold();
        Assert.True(row.LegalHold);
        row.ClearLegalHold();
        Assert.False(row.LegalHold);
        Assert.Throws<DomainValidationException>(() => row.ClearLegalHold());
    }

    [Fact]
    public void MarkSent_IsSetOnce()
    {
        var created = DateTime.UtcNow;
        var body = RenderBody(SubscriptionCancelReasons.Baja, created);
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-SENT",
            created, body, SubscriptionConstancia.PlaceholderTemplateKey, created);

        var sent = created.AddMinutes(5);
        row.MarkSent(sent);
        Assert.Equal(DateTime.SpecifyKind(sent, DateTimeKind.Utc), row.SentAt);
        Assert.Throws<DomainValidationException>(() => row.MarkSent(sent.AddMinutes(1)));
    }

    [Fact]
    public void Create_RejectsContentBodyContainingCancellationNote()
    {
        var created = DateTime.UtcNow;
        var note = "please cancel my plan ASAP-unique";
        var body = RenderBody(SubscriptionCancelReasons.Baja, created) + "\n" + note;
        Assert.Throws<DomainValidationException>(() =>
            SubscriptionConstancia.Create(
                StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-NOTE",
                created, body, SubscriptionConstancia.PlaceholderTemplateKey, created,
                forbiddenFreeText: note));
    }

    [Fact]
    public void Create_RejectsUnknownKind()
    {
        var now = DateTime.UtcNow;
        Assert.Throws<DomainValidationException>(() =>
            SubscriptionConstancia.Create(
                StoreId, SubId, CancelId, "Admin", "T-1", now,
                "templateKey=" + SubscriptionConstancia.PlaceholderTemplateKey,
                SubscriptionConstancia.PlaceholderTemplateKey, now));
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
            Channel = SubscriptionConstancia.ChannelPending,
        };
        var text = new PlaceholderConstanciaTemplateRenderer().Render(model);
        Assert.Contains("kind=Arrepentimiento", text);
        Assert.Contains("channel=Pendiente", text);
        Assert.Contains(StoreId.ToString("D"), text);
        Assert.DoesNotContain("constancia fehaciente", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domicilio", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PlaceholderRenderer_DoesNotInterpolateNote_EvenIfPresentOnRequest()
    {
        // Defense: renderer model has no Note field; Create rejects Note in body when provided.
        var props = typeof(ConstanciaTemplateModel).GetProperties().Select(p => p.Name).ToHashSet();
        Assert.DoesNotContain("Note", props);
    }
}
