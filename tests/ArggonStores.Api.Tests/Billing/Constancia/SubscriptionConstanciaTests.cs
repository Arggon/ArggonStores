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

    private static string RenderBody(string kind, DateTime requested, string tramiteId = "BAJA-TEST-1", string storeName = "Test Store")
    {
        var renderer = new PlaceholderConstanciaTemplateRenderer();
        return renderer.Render(new ConstanciaTemplateModel
        {
            TramiteId = tramiteId,
            StoreName = storeName,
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

        // Equal is a no-op; earlier throws (matches DB trigger — QA #2).
        row.ExtendRetainUntil(row.RetainUntil);
        Assert.Equal(new DateOnly(2036, 12, 31), row.RetainUntil);
        Assert.Throws<DomainValidationException>(() => row.ExtendRetainUntil(new DateOnly(2030, 1, 1)));
        Assert.Equal(new DateOnly(2036, 12, 31), row.RetainUntil);
    }

    [Fact]
    public void ExtendRetainUntil_EarlierDate_Throws()
    {
        var created = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var body = RenderBody(SubscriptionCancelReasons.Baja, created);
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-EARLIER",
            created, body, SubscriptionConstancia.PlaceholderTemplateKey, created);

        var ex = Assert.Throws<DomainValidationException>(() =>
            row.ExtendRetainUntil(row.RetainUntil.AddDays(-1)));
        Assert.Contains("only move later", ex.Message, StringComparison.OrdinalIgnoreCase);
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
    public void Create_AllowsNoteSubstringThatAppearsInTemplateOutput()
    {
        // Security P2: Note="Baja" must not block create — guard is structural (no Note on model).
        var created = DateTime.UtcNow;
        var body = RenderBody(SubscriptionCancelReasons.Baja, created);
        Assert.Contains("kind=Baja", body, StringComparison.Ordinal);

        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-NOTE-OK",
            created, body, SubscriptionConstancia.PlaceholderTemplateKey, created);
        Assert.Equal(SubscriptionCancelReasons.Baja, row.Kind);
    }

    [Fact]
    public void Create_AcceptsPlaceholderTemplateKey_WithEmbedMarker()
    {
        var created = DateTime.UtcNow;
        var key = ConstanciaTemplateKeys.Placeholder;
        var body = ConstanciaTemplateKeys.EmbedMarker(key) + "\ntramiteId=T-PH";
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "T-PH",
            created, body, key, created);
        Assert.Equal(key, row.TemplateKey);
        Assert.Contains(ConstanciaTemplateKeys.EmbedMarker(key), row.ContentBody, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_AcceptsArt10TerV1TemplateKey_WithEmbedMarker()
    {
        var created = DateTime.UtcNow;
        var key = ConstanciaTemplateKeys.Art10TerV1;
        var body = ConstanciaTemplateKeys.EmbedMarker(key) + "\ntramiteId=T-ART";
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Arrepentimiento, "T-ART",
            created, body, key, created);
        Assert.Equal(key, row.TemplateKey);
        Assert.Contains(ConstanciaTemplateKeys.EmbedMarker(key), row.ContentBody, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_RejectsUnknownTemplateKey()
    {
        var now = DateTime.UtcNow;
        var unknown = "constancia.forged.v9";
        var ex = Assert.Throws<DomainValidationException>(() =>
            SubscriptionConstancia.Create(
                StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "T-UNK", now,
                ConstanciaTemplateKeys.EmbedMarker(unknown) + "\ntramiteId=T-UNK",
                unknown, now));
        Assert.Contains("allowlisted", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Create_RejectsAllowedKey_WhenEmbedMarkerMissing()
    {
        var now = DateTime.UtcNow;
        var key = ConstanciaTemplateKeys.Art10TerV1;
        // Key appears as bare text, not the exact EmbedMarker format.
        var body = "key=" + key + "\ntramiteId=T-BARE";
        var ex = Assert.Throws<DomainValidationException>(() =>
            SubscriptionConstancia.Create(
                StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "T-BARE", now,
                body, key, now));
        Assert.Contains("template key missing", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConstanciaTemplateKeys_Allowed_ContainsBothKeys_AndEmbedMarkerFormat()
    {
        Assert.Contains(ConstanciaTemplateKeys.Placeholder, ConstanciaTemplateKeys.Allowed);
        Assert.Contains(ConstanciaTemplateKeys.Art10TerV1, ConstanciaTemplateKeys.Allowed);
        Assert.Equal(2, ConstanciaTemplateKeys.Allowed.Count);
        Assert.Equal(
            "templateKey=" + ConstanciaTemplateKeys.Placeholder,
            ConstanciaTemplateKeys.EmbedMarker(ConstanciaTemplateKeys.Placeholder));
        Assert.Equal(
            "templateKey=constancia.art10ter.v1",
            ConstanciaTemplateKeys.EmbedMarker(ConstanciaTemplateKeys.Art10TerV1));
    }

    [Fact]
    public void Create_RejectsUnknownKind()
    {
        var now = DateTime.UtcNow;
        Assert.Throws<DomainValidationException>(() =>
            SubscriptionConstancia.Create(
                StoreId, SubId, CancelId, "Admin", "T-1", now,
                ConstanciaTemplateKeys.EmbedMarker(SubscriptionConstancia.PlaceholderTemplateKey),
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
        // Defense: renderer model has no Note field (structural no-free-text guarantee).
        var props = typeof(ConstanciaTemplateModel).GetProperties().Select(p => p.Name).ToHashSet();
        Assert.DoesNotContain("Note", props);
        Assert.DoesNotContain("FreeText", props);
    }

    [Fact]
    public void PlaceholderRenderer_SanitizesStoreName_NewlinesAndControls()
    {
        var forged = "Shop\ndecidedAtUtc=2000-01-01\r\nchannel=forged\u0000X";
        var sanitized = PlaceholderConstanciaTemplateRenderer.SanitizeStoreName(forged);
        Assert.True(sanitized.All(c => c is not ('\n' or '\r' or '\0') && !char.IsControl(c)));
        Assert.Equal("ShopdecidedAtUtc=2000-01-01channel=forgedX", sanitized);

        var body = RenderBody(SubscriptionCancelReasons.Baja, DateTime.UtcNow, storeName: forged);
        Assert.Contains("storeName=ShopdecidedAtUtc=2000-01-01channel=forgedX", body);
        Assert.DoesNotContain("\ndecidedAtUtc=2000-01-01", body);
        // Body still has exactly one decidedAtUtc= line from the template itself.
        Assert.Equal(1, body.Split('\n').Count(l => l.StartsWith("decidedAtUtc=", StringComparison.Ordinal)));
    }

    [Fact]
    public void PlaceholderRenderer_CapsStoreNameLength()
    {
        var longName = new string('A', 200);
        var sanitized = PlaceholderConstanciaTemplateRenderer.SanitizeStoreName(longName);
        Assert.Equal(PlaceholderConstanciaTemplateRenderer.StoreNameRenderMaxLength, sanitized.Length);
    }
}
