using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;

public class MerchantAgreementVersionDisplayTests
{
    [Theory]
    [InlineData("2026-10-28-draft-744", true)]
    [InlineData("2026-10-28-DRAFT-1", true)]
    [InlineData("2026-11-01", false)]
    [InlineData("2026-11-01-v1", false)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void IsDraftVersion_UsesDraftTokenInId(string? id, bool expected) =>
        Assert.Equal(expected, MerchantAgreementVersionDisplay.IsDraftVersion(id));

    [Fact]
    public void TryFormatVersionDate_ReadsLeadingYyyyMmDd()
    {
        Assert.True(MerchantAgreementVersionDisplay.TryFormatVersionDate("2026-10-28-draft-744", out var label));
        Assert.Equal("28/10/2026", label);
    }

    [Theory]
    [InlineData("2026-10-28-draft-744", "Versión del 28/10/2026 (borrador)")]
    [InlineData("2026-11-15", "Vigente desde 15/11/2026")]
    [InlineData("2026-11-15-v2", "Vigente desde 15/11/2026")]
    public void FormatUserFacingLabel_DraftAndFinal(string id, string expected) =>
        Assert.Equal(expected, MerchantAgreementVersionDisplay.FormatUserFacingLabel(id));

    [Fact]
    public void FormatUserFacingLabel_MissingDate_ReturnsNull() =>
        Assert.Null(MerchantAgreementVersionDisplay.FormatUserFacingLabel("draft-only"));
}
