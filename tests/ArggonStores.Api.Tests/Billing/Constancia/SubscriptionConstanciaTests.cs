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

            IssuedAtUtc = requested,
            DecidedAtUtc = requested,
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
        // #1184 blocker 7: an undecided constancia stores NO decision date (no request-time fill).
        Assert.Null(row.DecidedAt);
        Assert.Null(row.EffectiveAt);
        Assert.False(row.LegalHold);
        Assert.Equal(SubscriptionConstancia.ComputeDefaultRetainUntil(requested), row.RetainUntil);
        Assert.Contains("templateKey=", body);
        Assert.Contains("tramiteId=BAJA-TEST-1", body);
        Assert.DoesNotContain("Ley 24.240", body); // no invented legal copy
    }

    [Fact]
    public void Create_WithDecision_StoresDecidedAndEffective()
    {
        var requested = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var decided = requested.AddMinutes(30);
        var body = RenderBody(SubscriptionCancelReasons.Arrepentimiento, requested);
        var renderer = new PlaceholderConstanciaTemplateRenderer();

        var row = SubscriptionConstancia.Create(
            StoreId,
            SubId,
            CancelId,
            SubscriptionCancelReasons.Arrepentimiento,
            "BAJA-TEST-2",
            requested,
            body,
            renderer.TemplateKey,
            requested,
            version: 2,
            decidedAtUtc: decided,
            effectiveAtUtc: decided);

        Assert.Equal(decided, row.DecidedAt);
        Assert.Equal(decided, row.EffectiveAt);
    }

    [Fact]
    public void Create_DecidedWithoutEffective_MirrorsDecided()
    {
        var requested = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var decided = requested.AddMinutes(30);
        var body = RenderBody(SubscriptionCancelReasons.Baja, requested);
        var renderer = new PlaceholderConstanciaTemplateRenderer();

        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-TEST-3",
            requested, body, renderer.TemplateKey, requested, decidedAtUtc: decided);

        Assert.Equal(decided, row.DecidedAt);
        Assert.Equal(decided, row.EffectiveAt);
    }

    [Fact]
    public void Create_EffectiveBeforeDecided_Throws()
    {
        var requested = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var body = RenderBody(SubscriptionCancelReasons.Baja, requested);
        var renderer = new PlaceholderConstanciaTemplateRenderer();

        Assert.Throws<DomainValidationException>(() => SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-TEST-5",
            requested, body, renderer.TemplateKey, requested,
            decidedAtUtc: requested.AddMinutes(5),
            effectiveAtUtc: requested));
    }

    [Fact]
    public void Create_EffectiveWithoutDecided_Throws()
    {
        var requested = DateTime.Parse("2026-11-03T15:00:00Z").ToUniversalTime();
        var body = RenderBody(SubscriptionCancelReasons.Baja, requested);
        var renderer = new PlaceholderConstanciaTemplateRenderer();

        Assert.Throws<DomainValidationException>(() => SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-TEST-4",
            requested, body, renderer.TemplateKey, requested,
            effectiveAtUtc: requested.AddMinutes(1)));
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
    public void Create_AcceptsArt10TerV1TemplateKey_WithoutEmbedMarker()
    {
        // Reviewer N3 / #1180: Legal art10ter.v1 body has no templateKey= marker.
        var created = DateTime.UtcNow;
        var key = ConstanciaTemplateKeys.Art10TerV1;
        var body = "Constancia de baja — art. 10 ter\nTrámite T-ART\nSin marcador de máquina.";
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Arrepentimiento, "T-ART",
            created, body, key, created);
        Assert.Equal(key, row.TemplateKey);
        Assert.DoesNotContain("templateKey=", row.ContentBody, StringComparison.Ordinal);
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
    public void Create_AcceptsAllowedKey_WhenEmbedMarkerMissing()
    {
        var now = DateTime.UtcNow;
        var key = ConstanciaTemplateKeys.Art10TerV1;
        var body = "Legal prose without machine marker for " + key;
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "T-BARE", now,
            body, key, now);
        Assert.Equal(key, row.TemplateKey);
    }

    [Fact]
    public void ConstanciaTemplateKeys_Allowed_ContainsBothKeys_EmbedMarkerOptionalForPlaceholder()
    {
        Assert.Contains(ConstanciaTemplateKeys.Placeholder, ConstanciaTemplateKeys.Allowed);
        Assert.Contains(ConstanciaTemplateKeys.Art10TerV1, ConstanciaTemplateKeys.Allowed);
        Assert.Equal(2, ConstanciaTemplateKeys.Allowed.Count);
        // EmbedMarker remains for the placeholder renderer only — not a Create() requirement.
        Assert.Equal(
            "templateKey=" + ConstanciaTemplateKeys.Placeholder,
            ConstanciaTemplateKeys.EmbedMarker(ConstanciaTemplateKeys.Placeholder));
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

            IssuedAtUtc = DateTime.Parse("2026-11-01T10:00:00Z").ToUniversalTime(),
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
    public void Delivery_Create_Delivered_SetsOutcomeAndChannel()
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

            IssuedAtUtc = requested,
            DecidedAtUtc = requested,
        });
        var row = SubscriptionConstancia.Create(
            StoreId, SubId, CancelId, SubscriptionCancelReasons.Baja, "BAJA-DELIVERED-1",
            requested, body, renderer.TemplateKey, requested);

        var at = requested.AddHours(1);
        var delivery = SubscriptionConstanciaDelivery.Create(
            row.Id, row.StoreId, SubscriptionConstanciaDelivery.ChannelEmail,
            SubscriptionConstanciaDelivery.OutcomeDelivered, at,
            SubscriptionConstanciaDelivery.MessageTypeAcuse, emailSendRecordId: Guid.NewGuid());

        Assert.Equal(SubscriptionConstanciaDelivery.OutcomeDelivered, delivery.Outcome);
        Assert.Equal(SubscriptionConstanciaDelivery.ChannelEmail, delivery.Channel);
        Assert.Equal(at, delivery.OccurredAt);
        Assert.Equal(row.Id, delivery.ConstanciaId);
        // Constancia itself stays pending forever.
        Assert.Equal(SubscriptionConstancia.DeliveryStatusPending, row.DeliveryStatus);
        Assert.Equal(SubscriptionConstancia.ChannelPending, row.Channel);
    }

    [Fact]
    public void Delivery_Create_Unknown_IsValidOutcome()
    {
        var at = DateTime.Parse("2026-11-03T15:30:00Z").ToUniversalTime();
        var delivery = SubscriptionConstanciaDelivery.Create(
            Guid.NewGuid(), StoreId, SubscriptionConstanciaDelivery.ChannelEmail,
            SubscriptionConstanciaDelivery.OutcomeUnknown, at,
            SubscriptionConstanciaDelivery.MessageTypeAcuse);

        Assert.Equal(SubscriptionConstanciaDelivery.OutcomeUnknown, delivery.Outcome);
        Assert.Null(delivery.EmailSendRecordId);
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

    [Fact]
    public void StoreNameSanitizer_StripsLineAndParagraphSeparators()
    {
        var forged = "Shop\u2028decidedAtUtc=2000-01-01\u2029channel=forged";
        var sanitized = ArggonStores.Domain.Billing.StoreNameSanitizer.ForDocument(forged);
        Assert.DoesNotContain('\u2028', sanitized);
        Assert.DoesNotContain('\u2029', sanitized);
        Assert.Equal("ShopdecidedAtUtc=2000-01-01channel=forged", sanitized);

        var body = RenderBody(SubscriptionCancelReasons.Baja, DateTime.UtcNow, storeName: forged);
        Assert.Contains("storeName=ShopdecidedAtUtc=2000-01-01channel=forged", body);
        Assert.Equal(1, body.Split('\n').Count(l => l.StartsWith("decidedAtUtc=", StringComparison.Ordinal)));
    }
}
