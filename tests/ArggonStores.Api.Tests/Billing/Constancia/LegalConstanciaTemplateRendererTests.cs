using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.Billing.Constancia;

public class LegalConstanciaTemplateRendererTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private readonly LegalConstanciaTemplateRenderer _sut = new();

    private static ConstanciaTemplateModel BaseModel(
        string kind,
        bool hasChannel = false,
        string? channelLabel = null,
        string? masked = null,
        bool isRefundDecided = true) =>
        new()
        {
            TramiteId = "BAJA-LEGAL-1",
            StoreId = StoreId,
            StoreName = "Tienda Demo",
            Kind = kind,
            RequestedAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(),

            IssuedAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(),
            DecidedAtUtc = DateTime.Parse("2026-11-03T18:45:00Z").ToUniversalTime(),
            EffectiveAtUtc = DateTime.Parse("2026-11-03T18:45:00Z").ToUniversalTime(),
            KindIsBaja = kind == SubscriptionCancelReasons.Baja,
            KindIsArrepentimiento = kind == SubscriptionCancelReasons.Arrepentimiento,
            IsRefundDecided = isRefundDecided,
            HasDeliveryChannel = hasChannel,
            ChannelLabel = channelLabel,
            MaskedEmail = masked,
        };

    [Fact]
    public void TemplateKey_IsLegalV1()
    {
        Assert.Equal(ConstanciaTemplateKeys.Art10TerV1, _sut.TemplateKey);
    }

    [Fact]
    public void StripFrontMatter_RemovesMaintainerYaml()
    {
        var raw = """
            ---
            status: provisional
            counsel_reviewed: false
            MAINTAINER NOTE
            ---

            # Constancia de Baja
            """;
        var stripped = LegalConstanciaTemplateRenderer.StripFrontMatter(raw);
        Assert.DoesNotContain("status:", stripped, StringComparison.Ordinal);
        Assert.DoesNotContain("counsel_reviewed", stripped, StringComparison.Ordinal);
        Assert.DoesNotContain("MAINTAINER", stripped, StringComparison.Ordinal);
        Assert.Contains("# Constancia de Baja", stripped, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_StripsFrontMatter_AndDoesNotLeakMaintainerTokens()
    {
        var text = _sut.Render(BaseModel(SubscriptionCancelReasons.Baja));
        Assert.DoesNotContain("counsel_reviewed", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MAINTAINER", text, StringComparison.Ordinal);
        Assert.DoesNotContain("status: provisional", text, StringComparison.Ordinal);
        Assert.DoesNotContain("path_in_repo", text, StringComparison.Ordinal);
        Assert.Contains("Constancia de Baja", text, StringComparison.Ordinal);
        Assert.Contains("Ley 24.240 art. 10 ter", text, StringComparison.Ordinal);
        Assert.DoesNotContain("templateKey=", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ReplacesFlatTokens_AndFormatsArtDates()
    {
        // 18:30 UTC → 15:30 ART (UTC-3); 18:45 UTC → 15:45 ART.
        var text = _sut.Render(BaseModel(SubscriptionCancelReasons.Baja));
        Assert.Contains("BAJA-LEGAL-1", text, StringComparison.Ordinal);
        Assert.Contains("Tienda Demo", text, StringComparison.Ordinal);
        Assert.Contains("03/11/2026 15:30", text, StringComparison.Ordinal);
        Assert.Contains("03/11/2026 15:45", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{TramiteId}}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{StoreName}}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{RequestedAt}}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{IssuedAt}}", text, StringComparison.Ordinal);
        Assert.Contains("| Emisión de esta constancia | 03/11/2026 15:30 (hora Argentina) |", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{DecidedAt}}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{Kind}}", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_Baja_IncludesBajaBlock_OmitsArrepentimiento()
    {
        var text = _sut.Render(BaseModel(SubscriptionCancelReasons.Baja));
        Assert.Contains("Tu baja quedó registrada", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Tu arrepentimiento quedó registrado", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{#if", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{/if}}", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_Arrepentimiento_IncludesArrepentimientoBlock_OmitsBaja()
    {
        var text = _sut.Render(BaseModel(SubscriptionCancelReasons.Arrepentimiento));
        Assert.Contains("Tu arrepentimiento quedó registrado", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Tu baja quedó registrada", text, StringComparison.Ordinal);
        Assert.Contains("Código Civil y Comercial art. 1110", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_WithoutDeliveryChannel_OmitsDeliveryRow()
    {
        var text = _sut.Render(BaseModel(SubscriptionCancelReasons.Baja, hasChannel: false));
        Assert.DoesNotContain("Medio de entrega de esta constancia", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Pendiente de envío", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{ChannelLabel}}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{MaskedEmail}}", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_WithDeliveryChannel_IncludesChannelLabelAndMaskedEmail()
    {
        var text = _sut.Render(BaseModel(
            SubscriptionCancelReasons.Baja,
            hasChannel: true,
            channelLabel: "Correo electrónico",
            masked: "m***@e***.com"));
        Assert.Contains("Medio de entrega de esta constancia", text, StringComparison.Ordinal);
        Assert.Contains("Correo electrónico a m***@e***.com", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{ChannelLabel}}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{MaskedEmail}}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{Channel}}", text, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatArt_UsesArgentinaTimezone()
    {
        var utc = DateTime.Parse("2026-06-15T12:00:00Z").ToUniversalTime();
        Assert.Equal("15/06/2026 09:00", LegalConstanciaTemplateRenderer.FormatArt(utc));
    }

    [Fact]
    public void Render_Body_HasNoTemplateKeyMarker_AndCreateAcceptsIt()
    {
        // Reviewer N1: #1181 Allowlist TemplateKey — Legal body must not start with templateKey=.
        var text = _sut.Render(BaseModel(SubscriptionCancelReasons.Baja));
        Assert.False(text.StartsWith("templateKey=", StringComparison.Ordinal));
        Assert.DoesNotContain("templateKey=", text, StringComparison.Ordinal);

        var now = DateTime.UtcNow;
        var row = SubscriptionConstancia.Create(
            StoreId,
            Guid.Parse("11111111-2222-3333-4444-555555555555"),
            Guid.Parse("99999999-8888-7777-6666-555555555555"),
            SubscriptionCancelReasons.Baja,
            "BAJA-NO-MARKER-1",
            requestedAtUtc: now,
            contentBody: text,
            templateKey: ConstanciaTemplateKeys.Art10TerV1,
            createdAtUtc: now,
            decidedAtUtc: now,
            effectiveAtUtc: now);
        Assert.Equal(ConstanciaTemplateKeys.Art10TerV1, row.TemplateKey);
        Assert.DoesNotContain("templateKey=", row.ContentBody, StringComparison.Ordinal);
    }


    [Fact]
    public void Render_Line1_WhenRefundDecided_UsesAsentadaWording()
    {
        // Legal comment 6644709558: restore bold DecidedAt + "bajo el código **{{TramiteId}}**".
        var model = new ConstanciaTemplateModel
        {
            TramiteId = "ARREP-DECIDED-1",
            StoreId = StoreId,
            StoreName = "Tienda Demo",
            Kind = SubscriptionCancelReasons.Arrepentimiento,
            RequestedAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(),

            IssuedAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(),
            DecidedAtUtc = DateTime.Parse("2026-11-03T18:45:00Z").ToUniversalTime(),
            EffectiveAtUtc = DateTime.Parse("2026-11-03T18:45:00Z").ToUniversalTime(),
            KindIsBaja = false,
            KindIsArrepentimiento = true,
            IsRefundDecided = true,
        };
        var text = _sut.Render(model);
        Assert.Contains(
            "La decisión sobre el reintegro quedó asentada el **03/11/2026 15:45** (hora Argentina), bajo el código **ARREP-DECIDED-1**.",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("todavía está pendiente", text, StringComparison.Ordinal);
        Assert.DoesNotContain("quedó asentada el pendiente", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{DecidedAt}}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{TramiteId}}", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_Line1_WhenRefundPending_UsesPendingWording_NoDate()
    {
        var model = new ConstanciaTemplateModel
        {
            TramiteId = "ARREP-PEND-1",
            StoreId = StoreId,
            StoreName = "Tienda Demo",
            Kind = SubscriptionCancelReasons.Arrepentimiento,
            RequestedAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(),

            IssuedAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(),
            DecidedAtUtc = null,
            EffectiveAtUtc = null,
            KindIsBaja = false,
            KindIsArrepentimiento = true,
            IsRefundDecided = false,
        };
        var text = _sut.Render(model);
        Assert.Contains(
            "La decisión sobre el reintegro todavía está pendiente. Cuando quede asentada, vas a poder consultarla en Mi suscripción con el código **ARREP-PEND-1**.",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("quedó asentada el", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{DecidedAt}}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{EffectiveAt}}", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_Line2_WhenRefundDecided_UsesEffectiveAt()
    {
        var text = _sut.Render(BaseModel(SubscriptionCancelReasons.Arrepentimiento, isRefundDecided: true));
        Assert.Contains("| Trámite efectivizado | 03/11/2026 15:45 (hora Argentina) |", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Pendiente de resolución", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_Line2_WhenRefundPending_UsesPendienteDeResolucion_NoDateSuffix()
    {
        var model = new ConstanciaTemplateModel
        {
            TramiteId = "ARREP-PEND-2",
            StoreId = StoreId,
            StoreName = "Tienda Demo",
            Kind = SubscriptionCancelReasons.Arrepentimiento,
            RequestedAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(),

            IssuedAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(),
            DecidedAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(), // must not leak
            EffectiveAtUtc = DateTime.Parse("2026-11-03T18:30:00Z").ToUniversalTime(),
            KindIsBaja = false,
            KindIsArrepentimiento = true,
            IsRefundDecided = false,
        };
        var text = _sut.Render(model);
        Assert.Contains("| Trámite efectivizado | Pendiente de resolución |", text, StringComparison.Ordinal);
        Assert.DoesNotContain("| Trámite efectivizado | 03/11/2026", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Pendiente de resolución (hora Argentina)", text, StringComparison.Ordinal);
    }


    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Render_DatosDelTramiteTable_StaysContiguous_AllBranches(
        bool isRefundDecided,
        bool hasChannel)
    {
        // QA low: blank lines from {{#if}} break the markdown table so "Trámite efectivizado"
        // and "Medio de entrega" render as loose paragraphs with literal pipes.
        var model = BaseModel(
            SubscriptionCancelReasons.Arrepentimiento,
            hasChannel: hasChannel,
            channelLabel: hasChannel ? "Correo electrónico" : null,
            masked: hasChannel ? "m***@e***.com" : null,
            isRefundDecided: isRefundDecided);
        var text = _sut.Render(model);

        var start = text.IndexOf("## Datos del trámite", StringComparison.Ordinal);
        var end = text.IndexOf("## Qué quedó registrado", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        var section = text[start..end].Replace("\r\n", "\n", StringComparison.Ordinal);
        var lines = section.Split('\n');
        var pipeIndices = new List<int>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].StartsWith('|'))
                pipeIndices.Add(i);
        }

        Assert.True(pipeIndices.Count >= 5, "header + separator + Pedido + Emisión + Trámite rows expected");
        for (var i = 1; i < pipeIndices.Count; i++)
            Assert.Equal(pipeIndices[i - 1] + 1, pipeIndices[i]);

        Assert.Contains("| Pedido registrado |", text, StringComparison.Ordinal);
        if (isRefundDecided)
            Assert.Contains("| Trámite efectivizado | 03/11/2026 15:45 (hora Argentina) |", text, StringComparison.Ordinal);
        else
            Assert.Contains("| Trámite efectivizado | Pendiente de resolución |", text, StringComparison.Ordinal);

        if (hasChannel)
            Assert.Contains("| Medio de entrega de esta constancia | Correo electrónico a m***@e***.com |", text, StringComparison.Ordinal);
        else
            Assert.DoesNotContain("Medio de entrega de esta constancia", text, StringComparison.Ordinal);

        // Loose pipe paragraphs would appear if a blank line split the table.
        Assert.DoesNotContain("\n\n| Trámite efectivizado |", section, StringComparison.Ordinal);
        Assert.DoesNotContain("\n\n| Medio de entrega", section, StringComparison.Ordinal);
    }

}
