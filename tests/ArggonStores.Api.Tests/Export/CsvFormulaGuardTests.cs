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
    [InlineData("\nCMD", "'\nCMD")]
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
    public void ToCsv_NeutralizesFormulaInjectionAcrossNewSections()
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
            OrderItems =
            [
                new MerchantOrderItemExportRow
                {
                    Id = Guid.Parse("10020000-0000-4000-8000-0000000000a1"),
                    OrderId = Guid.Parse("10020000-0000-4000-8000-0000000000a2"),
                    ProductId = Guid.Parse("10020000-0000-4000-8000-0000000000a3"),
                    ProductName = "=CMD|'/C calc'!A0",
                    Barcode = "123",
                    UnitPrice = 1m,
                    Quantity = 1m,
                    TaxRate = 0.21m,
                    LineSubTotal = 1m,
                    LineTaxTotal = 0.21m,
                    LineTotal = 1.21m,
                }
            ],
            StockMovements =
            [
                new MerchantStockMovementExportRow
                {
                    Id = Guid.Parse("10020000-0000-4000-8000-0000000000b1"),
                    ProductId = Guid.Parse("10020000-0000-4000-8000-0000000000a3"),
                    Quantity = 1m,
                    Type = "Outbound",
                    Reason = "Unspecified",
                    Notes = "+1-555-STOCK",
                    CreatedAt = DateTime.UnixEpoch,
                }
            ],
            CashShifts =
            [
                new MerchantCashShiftExportRow
                {
                    Id = Guid.Parse("10020000-0000-4000-8000-0000000000c2"),
                    CashierId = Guid.Parse("10020000-0000-4000-8000-0000000000c3"),
                    OpenedAt = DateTime.UnixEpoch,
                    OpeningBalance = 100m,
                    ExpectedBalance = 100m,
                    Status = "Open",
                    ReconciliationStatus = "Pending",
                    Notes = "@SUM(A1)",
                    Transactions =
                    [
                        new MerchantCashTransactionExportRow
                        {
                            Id = Guid.Parse("10020000-0000-4000-8000-0000000000c4"),
                            CashShiftId = Guid.Parse("10020000-0000-4000-8000-0000000000c2"),
                            Type = "Opening",
                            Amount = 100m,
                            Notes = "-100",
                            CreatedAt = DateTime.UnixEpoch,
                        }
                    ],
                }
            ],
        };

        var csv = MerchantDataExportService.ToCsv(doc);
        Assert.Contains("# orderItems", csv, StringComparison.Ordinal);
        Assert.Contains("# stockMovements", csv, StringComparison.Ordinal);
        Assert.Contains("# cashShifts", csv, StringComparison.Ordinal);
        Assert.Contains("# cashTransactions", csv, StringComparison.Ordinal);
        Assert.Contains("'=HYPERLINK", csv, StringComparison.Ordinal);
        Assert.Contains("'=CMD|'/C calc'!A0", csv, StringComparison.Ordinal);
        Assert.Contains("'+1-555-STOCK", csv, StringComparison.Ordinal);
        Assert.Contains("'@SUM(A1)", csv, StringComparison.Ordinal);
        Assert.Contains("'-100", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("\n=HYPERLINK", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("\n=CMD", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void ToCsv_NeutralizesReceptorNameStartingWithEquals()
    {
        var doc = new MerchantDataExportDocument
        {
            ExportedAtUtc = new DateTime(2026, 11, 10, 3, 0, 0, DateTimeKind.Utc),
            StoreId = Guid.Parse("10020000-0000-4000-8000-000000000001"),
            Store = new MerchantStoreExportRow
            {
                Id = Guid.Parse("10020000-0000-4000-8000-000000000001"),
                Name = "Tienda",
                Address = "Calle 1",
                Subdomain = "tienda",
                ReceptorName = "=CMD|'/C calc'!A0",
                CreatedAt = DateTime.UnixEpoch,
                UpdatedAt = DateTime.UnixEpoch,
            },
        };

        var csv = MerchantDataExportService.ToCsv(doc);
        Assert.Contains("# store", csv, StringComparison.Ordinal);
        Assert.Contains("'=CMD|'/C calc'!A0", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("\n=CMD", csv, StringComparison.Ordinal);
        Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex(@"(^|,)=CMD", System.Text.RegularExpressions.RegexOptions.Multiline), csv);
    }
}
