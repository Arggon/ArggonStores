using ArggonStores.Application.Export;
using ArggonStores.Shared.Export;

namespace ArggonStores.Tests.Export;

public class CsvFormulaGuardTests
{
    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+1234", "'+1234")]
    [InlineData("-1", "'-1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\tCMD", "'\tCMD")]
    [InlineData("\rCMD", "'\rCMD")]
    [InlineData("safe", "safe")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Neutralize_PrefixesFormulaStarters(string? input, string expected)
    {
        Assert.Equal(expected, CsvFormulaGuard.Neutralize(input));
    }

    [Fact]
    public void Cell_EscapesQuotesAndCommas_AndNeutralizes()
    {
        Assert.Equal("\"'=1,2\"\"3\"", CsvFormulaGuard.Cell("=1,2\"3"));
    }

    [Fact]
    public void ToCsv_NeutralizesCustomerNameStartingWithEquals()
    {
        var doc = new MerchantDataExportDocument
        {
            ExportedAtUtc = new DateTime(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc),
            StoreId = Guid.Parse("10020000-0000-4000-8000-000000000001"),
            Store = new MerchantStoreExportRow
            {
                Id = Guid.Parse("10020000-0000-4000-8000-000000000001"),
                Name = "Tienda",
                Address = "Calle 1",
                Subdomain = "tienda",
                CreatedAt = DateTime.UnixEpoch,
                UpdatedAt = DateTime.UnixEpoch,
            },
            Customers =
            [
                new MerchantCustomerExportRow
                {
                    Id = Guid.Parse("10020000-0000-4000-8000-0000000000c1"),
                    FullName = "=HYPERLINK(\"http://evil\")",
                    CreatedAt = DateTime.UnixEpoch,
                    UpdatedAt = DateTime.UnixEpoch,
                }
            ],
        };

        var csv = MerchantDataExportService.ToCsv(doc);
        Assert.Contains("'=HYPERLINK", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("\n=HYPERLINK", csv, StringComparison.Ordinal);
    }
}
