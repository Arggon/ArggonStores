using System.Text;
using System.Text.RegularExpressions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #757: the read-only dry-run script against a seeded double-count fixture. Asserts
/// option-1 and option-2 counts, StoreInventories stock delta 0, and that the script
/// changes no rows (BEGIN TRANSACTION READ ONLY … ROLLBACK).
/// </summary>
public class StockMovementDoubleCountDryRunTests : IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("75700000-0000-0000-0000-000000000101");
    private static readonly Guid OtherStoreId = Guid.Parse("75700000-0000-0000-0000-000000000102");
    private static readonly Guid CategoryId = Guid.Parse("75700000-0000-0000-0000-000000000103");
    private static readonly Guid ProductA = Guid.Parse("75700000-0000-0000-0000-000000000104");
    private static readonly Guid ProductB = Guid.Parse("75700000-0000-0000-0000-000000000105");

    // Eligible: one reserved + one sale for the same (token, product, qty).
    private static readonly Guid SaleDupA = Guid.Parse("75700000-0000-0000-0000-000000000201");
    private static readonly Guid ReservedDupA = Guid.Parse("75700000-0000-0000-0000-000000000202");
    private static readonly Guid SaleDupB = Guid.Parse("75700000-0000-0000-0000-000000000203");
    private static readonly Guid ReservedDupB = Guid.Parse("75700000-0000-0000-0000-000000000204");

    // Two-line same product (two reserved + two sale).
    private static readonly Guid SaleLine1 = Guid.Parse("75700000-0000-0000-0000-000000000211");
    private static readonly Guid SaleLine2 = Guid.Parse("75700000-0000-0000-0000-000000000212");
    private static readonly Guid ReservedLine1 = Guid.Parse("75700000-0000-0000-0000-000000000213");
    private static readonly Guid ReservedLine2 = Guid.Parse("75700000-0000-0000-0000-000000000214");

    private const string Cutoff = "2026-10-30T12:00:00Z";
    private static readonly DateTime BeforeCutoff = new(2026, 10, 20, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime AfterCutoff = new(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);

    private string _dbName = null!;

    public async Task InitializeAsync()
    {
        SharedPostgreSqlContainer.Retain();
        try
        {
            _dbName = $"sm757_{Guid.NewGuid():N}";
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
            await context.Database.MigrateAsync();
            await SeedFixtureAsync(context);
        }
        catch
        {
            await SharedPostgreSqlContainer.ReleaseAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            NpgsqlConnection.ClearAllPools();
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
        }
        finally
        {
            await SharedPostgreSqlContainer.ReleaseAsync();
        }
    }

    [Fact]
    public async Task DryRun_ReportsOption1AndOption2Counts_AndChangesNoRows()
    {
        var before = await SnapshotAsync();

        var (exit, output) = await RunDryRunAsync();
        Assert.True(exit == 0, output);

        Assert.Contains("=== option1_rows_to_delete ===", output);
        Assert.Contains("=== option1_summary ===", output);
        Assert.Contains("=== option1_stock_deltas ===", output);
        Assert.Contains("=== option1_after_if_applied ===", output);
        Assert.Contains("=== option2_rows_to_delete ===", output);
        Assert.Contains("=== option2_summary ===", output);

        // Option 1: 1 (tok-dup A) + 1 (tok-dup B) + 2 (tok-2line) = 4 sale rows, units 2+3+1+1 = 7, 2 orders.
        AssertSummary(output, "option1_summary", duplicateRows: 4, overcountedUnits: 7, orders: 2);
        AssertStockDeltas(output, inventoriesDelta: 0, movementUnitsRemoved: 7);

        // Option 2: same eligibility → 4 reservation rows, same units/orders.
        AssertSummary(output, "option2_summary", duplicateRows: 4, overcountedUnits: 7, orders: 2);

        Assert.Contains(SaleDupA.ToString(), output);
        Assert.Contains(SaleDupB.ToString(), output);
        Assert.Contains(SaleLine1.ToString(), output);
        Assert.Contains(SaleLine2.ToString(), output);
        Assert.Contains(ReservedDupA.ToString(), output);
        Assert.Contains(ReservedDupB.ToString(), output);
        Assert.Contains(ReservedLine1.ToString(), output);
        Assert.Contains(ReservedLine2.ToString(), output);

        // Mismatch group is listed for spot check; released / post-cutoff / other-store are not.
        Assert.Contains("tok-mismatch", output);
        Assert.DoesNotContain("tok-released", output);
        Assert.DoesNotContain("tok-post", output);
        Assert.DoesNotContain("tok-other", output);

        var after = await SnapshotAsync();
        Assert.Equal(before.RowCount, after.RowCount);
        Assert.Equal(before.IdFingerprint, after.IdFingerprint);
        Assert.Equal(before.InventoryStock, after.InventoryStock);
    }

    [Fact]
    public async Task DryRun_MissingStoreId_FailsWithExit3()
    {
        var (exit, output) = await RunPsqlAsync($"-v cutoff='{Cutoff}'");
        Assert.True(exit == 3, output);
        Assert.Contains("store_id", output);
    }

    private async Task SeedFixtureAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;
        context.Stores.Add(new Store(StoreId, "757 DryRun", "1 Test St", null, null, null, null, null, null, "dryrun-757", now));
        context.Stores.Add(new Store(OtherStoreId, "757 Other", "2 Test St", null, null, null, null, null, null, "dryrun-757-o", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "757 DryRun" });
        context.Products.Add(new Product(ProductA, "DRY757A", "Product A", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        context.Products.Add(new Product(ProductB, "DRY757B", "Product B", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, ProductA, 100m, 1, now));
        context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, ProductB, 100m, 1, now));

        // Eligible double-count: product A qty 2, product B qty 3.
        AddPair(context, ReservedDupA, SaleDupA, StoreId, ProductA, "tok-dup", 2m, BeforeCutoff);
        AddPair(context, ReservedDupB, SaleDupB, StoreId, ProductB, "tok-dup", 3m, BeforeCutoff);

        // Two lines, same product (aggregated match).
        context.StockMovements.Add(Movement(ReservedLine1, StoreId, ProductA, 1m, BeforeCutoff, $"Order tok-2line reserved"));
        context.StockMovements.Add(Movement(ReservedLine2, StoreId, ProductA, 1m, BeforeCutoff.AddMinutes(1), $"Order tok-2line reserved"));
        context.StockMovements.Add(Movement(SaleLine1, StoreId, ProductA, 1m, BeforeCutoff.AddMinutes(2), $"Ecommerce Order tok-2line"));
        context.StockMovements.Add(Movement(SaleLine2, StoreId, ProductA, 1m, BeforeCutoff.AddMinutes(3), $"Ecommerce Order tok-2line"));

        // Released-then-paid: must be skipped (inbound release makes a later Paid a real second deduction).
        context.StockMovements.Add(Movement(Guid.NewGuid(), StoreId, ProductA, 1m, BeforeCutoff, "Order tok-released reserved"));
        context.StockMovements.Add(Movement(Guid.NewGuid(), StoreId, ProductA, 1m, BeforeCutoff.AddMinutes(1), "Order tok-released reservation released", MovementType.Inbound));
        context.StockMovements.Add(Movement(Guid.NewGuid(), StoreId, ProductA, 1m, BeforeCutoff.AddMinutes(2), "Ecommerce Order tok-released"));

        // Quantity mismatch: listed under skipped, not deleted.
        context.StockMovements.Add(Movement(Guid.NewGuid(), StoreId, ProductA, 1m, BeforeCutoff, "Order tok-mismatch reserved"));
        context.StockMovements.Add(Movement(Guid.NewGuid(), StoreId, ProductA, 2m, BeforeCutoff.AddMinutes(1), "Ecommerce Order tok-mismatch"));

        // Post-cutoff: ignored.
        AddPair(context, Guid.NewGuid(), Guid.NewGuid(), StoreId, ProductA, "tok-post", 1m, AfterCutoff);

        // Other store: ignored when scoped to StoreId.
        AddPair(context, Guid.NewGuid(), Guid.NewGuid(), OtherStoreId, ProductA, "tok-other", 1m, BeforeCutoff);

        await context.SaveChangesAsync();
    }

    private static void AddPair(
        PosDbContext context,
        Guid reservedId,
        Guid saleId,
        Guid storeId,
        Guid productId,
        string token,
        decimal qty,
        DateTime at)
    {
        context.StockMovements.Add(Movement(reservedId, storeId, productId, qty, at, $"Order {token} reserved"));
        context.StockMovements.Add(Movement(saleId, storeId, productId, qty, at.AddMinutes(5), $"Ecommerce Order {token}"));
    }

    private static StockMovement Movement(Guid id, Guid storeId, Guid productId, decimal qty, DateTime at, string notes, MovementType type = MovementType.Outbound) =>
        new()
        {
            Id = id,
            StoreId = storeId,
            ProductId = productId,
            Quantity = qty,
            Type = type,
            CreatedAt = at,
            Notes = notes
        };

    private async Task<(long RowCount, string IdFingerprint, decimal InventoryStock)> SnapshotAsync()
    {
        await using var context = CreateContext();
        var ids = await context.StockMovements.AsNoTracking()
            .OrderBy(m => m.Id)
            .Select(m => m.Id.ToString() + ":" + m.Quantity)
            .ToListAsync();
        var stock = await context.StoreInventories.AsNoTracking()
            .Where(si => si.StoreId == StoreId)
            .SumAsync(si => si.Stock);
        return (ids.Count, string.Join("|", ids), stock);
    }

    private Task<(long Exit, string Output)> RunDryRunAsync() =>
        RunPsqlAsync($"-v store_id={StoreId} -v cutoff='{Cutoff}'");

    private async Task<(long Exit, string Output)> RunPsqlAsync(string vars)
    {
        var container = SharedPostgreSqlContainer.Container;
        var script = "757-stock-movement-double-count.dry-run.sql";
        var path = $"/tmp/{Guid.NewGuid():N}-{script}";
        var bytes = await File.ReadAllBytesAsync(Path.Combine(RepoRoot(), "scripts", "ArggonStores.DbScripts", "sql", script));
        await container.CopyAsync(bytes, path);
        var cmd = $"psql -U postgres -d {_dbName} -X {vars} -f {path}";
        var result = await container.ExecAsync(["sh", "-c", cmd]);
        return (result.ExitCode ?? -1, new StringBuilder(result.Stdout).Append(result.Stderr).ToString());
    }

    private PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(SharedPostgreSqlContainer.GetConnectionString(_dbName))
            .Options;
        return new PosDbContext(options);
    }

    private static void AssertSummary(string output, string section, int duplicateRows, int overcountedUnits, int orders)
    {
        var block = Section(output, section);
        // Aligned psql: header then data row. Match the three leading numeric columns.
        var match = Regex.Match(
            block,
            @"^\s*" + duplicateRows + @"\s*\|\s*" + overcountedUnits + @"(?:\.0+)?\s*\|\s*" + orders + @"\s*\|",
            RegexOptions.Multiline);
        Assert.True(match.Success, $"Expected {section} duplicate_rows={duplicateRows} overcounted_units={overcountedUnits} orders={orders} in:\n{block}");
    }

    private static void AssertStockDeltas(string output, int inventoriesDelta, int movementUnitsRemoved)
    {
        var block = Section(output, "option1_stock_deltas");
        var match = Regex.Match(
            block,
            @"^\s*" + inventoriesDelta + @"\s*\|\s*" + movementUnitsRemoved + @"(?:\.0+)?\s*$",
            RegexOptions.Multiline);
        Assert.True(match.Success, $"Expected stock deltas {inventoriesDelta}|{movementUnitsRemoved} in:\n{block}");
    }

    private static string Section(string output, string name)
    {
        var marker = $"=== {name} ===";
        var start = output.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Missing section {marker} in:\n{output}");
        start += marker.Length;
        var next = output.IndexOf("=== ", start, StringComparison.Ordinal);
        return next < 0 ? output[start..] : output[start..next];
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (ArggonStores.slnx) not found.");
    }
}
