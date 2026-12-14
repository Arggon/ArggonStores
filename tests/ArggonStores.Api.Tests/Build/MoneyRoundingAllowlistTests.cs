using System.Text.RegularExpressions;

namespace ArggonStores.Tests.Build;

public class MoneyRoundingAllowlistTests
{
    private static readonly IReadOnlyDictionary<string, string> AllowedRelativePaths =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["src/shared/ArggonStores.Shared/Formatting/MoneyMath.cs"] =
                "The shared implementation of the money rounding rule itself.",
            ["src/shared/ArggonStores.Shared/Cart/CartItem.cs"] =
                "Snaps a quantity to its unit grid of weight steps or whole units, a quantity rule, not money.",
            ["src/api/ArggonStores.Domain/Money.cs"] =
                "The Domain project references no other project and keeps its own Money.Round.",
            ["src/api/ArggonStores.Domain/Entities/MonotributoTripwireAudit.cs"] =
                "Domain audit entity snapshots ARS caps and 6-decimal ratios; the Domain project references no other project.",
            ["src/api/ArggonStores.Application/Billing/BandGmvMath.cs"] =
                "Billing ARS band math: 30-day GMV equivalents, amount comparisons and an idempotency key string, a separate billing pipeline.",
            ["src/api/ArggonStores.Application/Billing/Invoicing/PlatformFacturaCMoney.cs"] =
                "Validates that an invoiced ARS amount already has at most 2 decimals before mapping the invoice.",
            ["src/api/ArggonStores.Application/Billing/Monotributo/MonotributoArsFormat.cs"] =
                "Rounds an ARS amount before rendering it as a display string for Monotributo billing.",
            ["src/api/ArggonStores.Application/Billing/Monotributo/MonotributoRollingIngresoMath.cs"] =
                "Monotributo rolling ARS income netting and annualization, a separate billing pipeline.",
            ["src/api/ArggonStores.Application/Billing/Monotributo/MonotributoTripwireEvaluator.cs"] =
                "Monotributo cap classification: ARS metric and cap at 2 decimals plus a usage ratio at 6 decimals.",
            ["src/api/ArggonStores.Application/Billing/Monotributo/MonotributoTripwireTracker.cs"] =
                "Projects paying MRR to an annual ARS figure for Monotributo tripwire tracks.",
            ["src/api/ArggonStores.Application/Billing/Monotributo/MonotributoUnitPriceRule.cs"] =
                "Normalizes ARS unit price and cap before a Monotributo unit-price limit check.",
            ["src/api/ArggonStores.Application/Reports/ReportService.cs"] =
                "Average ticket of a sales report window, a report aggregate, not a charged amount.",
            ["src/api/ArggonStores.Infrastructure/Billing/Monotributo/MonotributoPayingMrrQuery.cs"] =
                "Rounds the summed paying MRR ARS read from subscriptions in a billing query.",
            ["src/api/ArggonStores.Infrastructure/Billing/SaleStoreVolumeSnapshotSource.cs"] =
                "Rounds 90-day ARS GMV into a store volume snapshot, a billing pipeline.",
            ["src/blazor/ArggonStores.Web/Formatting.cs"] =
                "Formats a quantity for display as whole units, a quantity rule, not money.",
            ["src/blazor/ArggonStores.Web/Components/Inventory/InventoryStockModal.razor.cs"] =
                "Normalizes stock input to 3 weight decimals or whole units, a quantity rule, not money.",
            ["src/blazor/ArggonStores.Web/Components/Storefront/StorefrontCartAside.razor.cs"] =
                "Splits the cart tax total across tax-rate groups client-side and reconciles the residual.",
            ["src/blazor/ArggonStores.Web/Services/CartStateBase.cs"] =
                "Blazor cart money rounding helper shared by the POS and storefront cart states, the same rule left for a follow-up slice."
        };

    private static readonly Regex CallSite = new(
        @"\b(?:Math|decimal)\.Round\s*\([^;]*MidpointRounding\.AwayFromZero",
        RegexOptions.Compiled);

    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void MoneyRounding_CallSites_AreAllowlisted()
    {
        var srcRoot = Path.Combine(RepoRoot, "src");
        Assert.True(Directory.Exists(srcRoot), $"src/ not found under {RepoRoot}");

        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');
            var text = File.ReadAllText(file);
            if (!CallSite.IsMatch(text))
            {
                continue;
            }

            if (!AllowedRelativePaths.ContainsKey(relative))
            {
                offenders.Add(relative);
            }
        }

        Assert.True(
            offenders.Count == 0,
            "Money must be rounded through MoneyMath.Round (ArggonStores.Shared). " +
            "A new Math.Round or decimal.Round with MidpointRounding.AwayFromZero fails the build. " +
            "Add an allowlist entry with a reason only for non-money rounding:\n  - " +
            string.Join("\n  - ", offenders));
    }

    [Fact]
    public void Allowlist_Entries_ExistOnDisk()
    {
        foreach (var relative in AllowedRelativePaths.Keys)
        {
            var full = Path.Combine(RepoRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"Allowlist entry missing on disk: {relative}");
        }
    }
}
