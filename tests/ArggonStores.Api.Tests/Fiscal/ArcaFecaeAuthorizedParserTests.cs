using ArggonStores.Domain.Fiscal;

namespace ArggonStores.Tests.Fiscal;

public class ArcaFecaeAuthorizedParserTests
{
    // Source: ARCA "Manual para el desarrollador", RG 4291 – Proyecto FE v4.8,
    // revisión correspondiente al 1 de diciembre de 2026,
    // https://www.arca.gob.ar/fe/ayuda/documentos/wsfev1-RG-4291.pdf
    // Section: FECAESolicitar — Mensaje de respuesta / Ejemplos (Ejemplo 1).
    // Official dates are yyyyMMdd; the response has CbteDesde/CbteHasta and no ImpTotal or CbteNro.

    private const string DummyCuit = "20111111112";
    private const string DummyCae = "12345678901234";

    [Fact]
    public void TryParse_OfficialEjemplo1_ReadsDetailAndHeaderFields()
    {
        var outcome = ArcaFecaeAuthorizedParser.TryParse(ArcaFecaeSolicitarResponseXml.OfficialEjemplo1);

        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.None, outcome.Failure);
        Assert.NotNull(outcome.Value);
        var parsed = outcome.Value!;
        Assert.Equal("A", parsed.Resultado);
        Assert.Equal("41124578989845", parsed.Cae);
        Assert.Equal(new DateOnly(2010, 9, 13), parsed.CaeFchVto);
        Assert.Equal(12, parsed.PtoVta);
        Assert.Equal(1, parsed.CbteTipo);
        Assert.Equal(1, parsed.CbteDesde);
        Assert.Equal(1, parsed.CbteHasta);
        Assert.Equal(20111111112L, parsed.DocNro);

        Assert.Equal(
            ArcaFecaeAuthorizedParser.FailureKind.None,
            ArcaFecaeAuthorizedParser.ValidateAgainstInvoice(
                parsed, expectedPtoVta: 12, expectedCbteTipo: 1, expectedCbteNro: 1, expectedDocNro: 20111111112L));
    }

    [Fact]
    public void TryParse_PrefixedSoapEnvelope_UsesLocalNames()
    {
        var xml = ArcaFecaeSolicitarResponseXml.BuildAuthorized(
            issuerCuit: DummyCuit,
            ptoVta: 2,
            cbteTipo: 11,
            cbteNro: 7,
            docTipo: 80,
            docNro: 20111111112L,
            concepto: 2,
            cbteFch: new DateOnly(2026, 11, 9),
            cae: DummyCae,
            caeFchVto: new DateOnly(2026, 11, 16),
            prefixed: true);

        var outcome = ArcaFecaeAuthorizedParser.TryParse(xml);

        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.None, outcome.Failure);
        Assert.NotNull(outcome.Value);
        var parsed = outcome.Value!;
        Assert.Equal(DummyCae, parsed.Cae);
        Assert.Equal(new DateOnly(2026, 11, 16), parsed.CaeFchVto);
        Assert.Equal(2, parsed.PtoVta);
        Assert.Equal(11, parsed.CbteTipo);
        Assert.Equal(7, parsed.CbteDesde);
        Assert.Equal(7, parsed.CbteHasta);
        Assert.Equal("A", parsed.Resultado);
    }

    [Fact]
    public void TryParse_YyyyMMddDates_AreAccepted()
    {
        var xml = ArcaFecaeSolicitarResponseXml.BuildAuthorized(
            issuerCuit: DummyCuit, ptoVta: 2, cbteTipo: 11, cbteNro: 1,
            docTipo: 80, docNro: 20111111112L, concepto: 2,
            cbteFch: new DateOnly(2026, 11, 9), cae: DummyCae,
            caeFchVto: new DateOnly(2026, 11, 16));
        Assert.Contains("<CAEFchVto>20261116</CAEFchVto>", xml, StringComparison.Ordinal);
        Assert.Contains("<CbteFch>20261109</CbteFch>", xml, StringComparison.Ordinal);

        var parsed = ArcaFecaeAuthorizedParser.TryParse(xml).Value;
        Assert.NotNull(parsed);
        Assert.Equal(new DateOnly(2026, 11, 16), parsed.CaeFchVto);
    }

    [Fact]
    public void TryParse_AbsentImpTotal_StillSucceeds()
    {
        var xml = ArcaFecaeSolicitarResponseXml.BuildAuthorized(
            issuerCuit: DummyCuit, ptoVta: 2, cbteTipo: 11, cbteNro: 1,
            docTipo: 80, docNro: 20111111112L, concepto: 2,
            cbteFch: new DateOnly(2026, 11, 9), cae: DummyCae,
            caeFchVto: new DateOnly(2026, 11, 16));
        Assert.DoesNotContain("ImpTotal", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("CbteNro", xml, StringComparison.Ordinal);

        var outcome = ArcaFecaeAuthorizedParser.TryParse(xml);
        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.None, outcome.Failure);
        Assert.Equal(
            ArcaFecaeAuthorizedParser.FailureKind.None,
            ArcaFecaeAuthorizedParser.ValidateAgainstInvoice(
                outcome.Value!, expectedPtoVta: 2, expectedCbteTipo: 11, expectedCbteNro: 1, expectedDocNro: 20111111112L));
    }

    [Fact]
    public void TryParse_ResultadoComesFromDetResponse_NotFirstInDocument()
    {
        var xml = ArcaFecaeSolicitarResponseXml.BuildAuthorized(
            issuerCuit: DummyCuit, ptoVta: 2, cbteTipo: 11, cbteNro: 1,
            docTipo: 80, docNro: 20111111112L, concepto: 2,
            cbteFch: new DateOnly(2026, 11, 9), cae: DummyCae,
            caeFchVto: new DateOnly(2026, 11, 16),
            cabResultado: "A",
            detResultado: "R");

        var outcome = ArcaFecaeAuthorizedParser.TryParse(xml);
        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.None, outcome.Failure);
        Assert.Equal("R", outcome.Value!.Resultado);
        Assert.Equal(
            ArcaFecaeAuthorizedParser.FailureKind.MissingRequired,
            ArcaFecaeAuthorizedParser.ValidateAgainstInvoice(
                outcome.Value, expectedPtoVta: 2, expectedCbteTipo: 11, expectedCbteNro: 1, expectedDocNro: 20111111112L));
    }

    [Fact]
    public void ValidateAgainstInvoice_CbteDesdeNotEqualCbteHasta_IsFieldMismatch()
    {
        var xml = ArcaFecaeSolicitarResponseXml.BuildAuthorized(
            issuerCuit: DummyCuit, ptoVta: 2, cbteTipo: 11, cbteNro: 1,
            docTipo: 80, docNro: 20111111112L, concepto: 2,
            cbteFch: new DateOnly(2026, 11, 9), cae: DummyCae,
            caeFchVto: new DateOnly(2026, 11, 16),
            cbteHasta: 2);

        var parsed = ArcaFecaeAuthorizedParser.TryParse(xml).Value;
        Assert.NotNull(parsed);
        Assert.Equal(1, parsed.CbteDesde);
        Assert.Equal(2, parsed.CbteHasta);
        Assert.Equal(
            ArcaFecaeAuthorizedParser.FailureKind.FieldMismatch,
            ArcaFecaeAuthorizedParser.ValidateAgainstInvoice(
                parsed, expectedPtoVta: 2, expectedCbteTipo: 11, expectedCbteNro: 1, expectedDocNro: 20111111112L));
    }

    [Fact]
    public void ValidateAgainstInvoice_CbteDesdeHastaNotExpectedNumber_IsFieldMismatch()
    {
        var xml = ArcaFecaeSolicitarResponseXml.BuildAuthorized(
            issuerCuit: DummyCuit, ptoVta: 2, cbteTipo: 11, cbteNro: 99,
            docTipo: 80, docNro: 20111111112L, concepto: 2,
            cbteFch: new DateOnly(2026, 11, 9), cae: DummyCae,
            caeFchVto: new DateOnly(2026, 11, 16));

        var parsed = ArcaFecaeAuthorizedParser.TryParse(xml).Value;
        Assert.NotNull(parsed);
        Assert.Equal(
            ArcaFecaeAuthorizedParser.FailureKind.FieldMismatch,
            ArcaFecaeAuthorizedParser.ValidateAgainstInvoice(
                parsed, expectedPtoVta: 2, expectedCbteTipo: 11, expectedCbteNro: 1, expectedDocNro: 20111111112L));
    }

    [Fact]
    public void TryParse_MissingCbteDesde_IsMissingRequired()
    {
        var xml = ArcaFecaeSolicitarResponseXml.OfficialEjemplo1
            .Replace("<CbteDesde>1</CbteDesde>", "", StringComparison.Ordinal);

        var outcome = ArcaFecaeAuthorizedParser.TryParse(xml);
        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.MissingRequired, outcome.Failure);
        Assert.Null(outcome.Value);
    }

    [Theory]
    [InlineData("1234567890123")]   // 13 digits
    [InlineData("123456789012345")] // 15 digits
    [InlineData("1234567890123A")]  // non-numeric
    [InlineData("")]                // empty
    public void TryParse_NonFourteenDigitCae_IsMissingRequired(string cae)
    {
        var xml = ArcaFecaeSolicitarResponseXml.BuildAuthorized(
            issuerCuit: DummyCuit, ptoVta: 2, cbteTipo: 11, cbteNro: 1,
            docTipo: 80, docNro: 20111111112L, concepto: 2,
            cbteFch: new DateOnly(2026, 11, 9), cae: cae,
            caeFchVto: new DateOnly(2026, 11, 16));

        var outcome = ArcaFecaeAuthorizedParser.TryParse(xml);
        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.MissingRequired, outcome.Failure);
        Assert.Null(outcome.Value);
    }

    [Fact]
    public void TryParse_Doctype_IsUntrustedParse()
    {
        var xml = """
            <!DOCTYPE foo [<!ENTITY xxe SYSTEM "file:///etc/passwd">]>
            """ + ArcaFecaeSolicitarResponseXml.OfficialEjemplo1;

        var outcome = ArcaFecaeAuthorizedParser.TryParse(xml);
        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.UntrustedParse, outcome.Failure);
        Assert.Null(outcome.Value);
    }

    [Fact]
    public void TryParse_NullOrEmpty_IsUntrustedParse()
    {
        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.UntrustedParse, ArcaFecaeAuthorizedParser.TryParse(null).Failure);
        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.UntrustedParse, ArcaFecaeAuthorizedParser.TryParse("").Failure);
        Assert.Equal(ArcaFecaeAuthorizedParser.FailureKind.UntrustedParse, ArcaFecaeAuthorizedParser.TryParse("   ").Failure);
    }

    [Fact]
    public void Fixture_IsScrubbed_NoTokenOrSign()
    {
        Assert.False(ArcaXmlSanitizer.ContainsSecretTags(ArcaFecaeSolicitarResponseXml.OfficialEjemplo1));
        var built = ArcaFecaeSolicitarResponseXml.BuildAuthorized(
            issuerCuit: DummyCuit, ptoVta: 2, cbteTipo: 11, cbteNro: 1,
            docTipo: 80, docNro: 20111111112L, concepto: 2,
            cbteFch: new DateOnly(2026, 11, 9), cae: DummyCae,
            caeFchVto: new DateOnly(2026, 11, 16));
        Assert.False(ArcaXmlSanitizer.ContainsSecretTags(built));
        Assert.DoesNotContain("Token", built, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Sign", built, StringComparison.OrdinalIgnoreCase);
    }
}
