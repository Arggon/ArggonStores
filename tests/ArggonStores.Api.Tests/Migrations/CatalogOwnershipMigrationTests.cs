using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Migrations;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// Issue #729: the <c>AddCatalogOwnership</c> backfill. There is no creator data, so a
/// product is Store-owned only when exactly one store actively links it (inactive links
/// are not linkers); multi-store and unlinked
/// products are Platform. A category is Store-owned only when all its active products belong
/// to one store (soft-deleted products are ignored); mixed and empty categories are Platform. The CHECK constraint must reject
/// any other OwnerType/OwnerStoreId combination, and re-running the backfill changes nothing.
/// </summary>
public class CatalogOwnershipMigrationTests : IAsyncLifetime
{
    private const string MigrationSuffix = "AddCatalogOwnership";
    private const string DatabaseName = "catalog_ownership_migration_tests";

    private static readonly Guid Store1 = Guid.Parse("a7290000-0000-0000-0000-000000000001");
    private static readonly Guid Store2 = Guid.Parse("a7290000-0000-0000-0000-000000000002");
    private static readonly Guid SingleStoreCategory = Guid.Parse("c7290000-0000-0000-0000-000000000001");
    private static readonly Guid MixedCategory = Guid.Parse("c7290000-0000-0000-0000-000000000002");
    private static readonly Guid EmptyCategory = Guid.Parse("c7290000-0000-0000-0000-000000000003");
    private static readonly Guid SingleLinked = Guid.Parse("b7290000-0000-0000-0000-000000000001");
    private static readonly Guid MultiLinked = Guid.Parse("b7290000-0000-0000-0000-000000000002");
    private static readonly Guid Unlinked = Guid.Parse("b7290000-0000-0000-0000-000000000003");
    private static readonly Guid SingleLinkedInMixed = Guid.Parse("b7290000-0000-0000-0000-000000000004");
    // Low 1: Store1 active + Store2 inactive link -> Store1 (inactive links are not linkers).
    private static readonly Guid ActivePlusInactiveLink = Guid.Parse("b7290000-0000-0000-0000-000000000005");
    // Low 1: only an inactive link -> Platform (unlinked bucket).
    private static readonly Guid OnlyInactiveLink = Guid.Parse("b7290000-0000-0000-0000-000000000006");
    // Low 2: soft-deleted product owned by Store2 sitting in a Store1 category is ignored.
    private static readonly Guid SoftDeletedOtherStore = Guid.Parse("b7290000-0000-0000-0000-000000000007");
    private static readonly Guid SoftDeletedOnly = Guid.Parse("b7290000-0000-0000-0000-000000000008");
    private static readonly Guid SoftDeletedOnlyCategory = Guid.Parse("c7290000-0000-0000-0000-000000000004");

    private string _connectionString = null!;

    public async Task InitializeAsync()
    {
        SharedPostgreSqlContainer.Retain();
        try
        {
            _connectionString = SharedPostgreSqlContainer.GetConnectionString(DatabaseName);

            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
            await context.Database.MigrateAsync(GetMigrationBefore(context));
            await SeedLegacyCatalogAsync();
            await context.Database.MigrateAsync();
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
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
        }
        finally
        {
            await SharedPostgreSqlContainer.ReleaseAsync();
        }
    }

    [Fact]
    public async Task Backfill_Products_SingleLinkerIsStoreOwned_OthersArePlatform()
    {
        await using var context = CreateContext();
        var products = await context.Products.AsNoTracking().ToDictionaryAsync(p => p.Id);

        AssertOwner(OwnerType.Store, Store1, products[SingleLinked].OwnerType, products[SingleLinked].OwnerStoreId);
        AssertOwner(OwnerType.Store, Store1, products[SingleLinkedInMixed].OwnerType, products[SingleLinkedInMixed].OwnerStoreId);
        AssertOwner(OwnerType.Platform, null, products[MultiLinked].OwnerType, products[MultiLinked].OwnerStoreId);
        AssertOwner(OwnerType.Platform, null, products[Unlinked].OwnerType, products[Unlinked].OwnerStoreId);
        AssertOwner(OwnerType.Store, Store1, products[ActivePlusInactiveLink].OwnerType, products[ActivePlusInactiveLink].OwnerStoreId);
        AssertOwner(OwnerType.Platform, null, products[OnlyInactiveLink].OwnerType, products[OnlyInactiveLink].OwnerStoreId);
        AssertOwner(OwnerType.Store, Store2, products[SoftDeletedOtherStore].OwnerType, products[SoftDeletedOtherStore].OwnerStoreId);
    }

    [Fact]
    public async Task Backfill_Categories_SingleStoreIsStoreOwned_MixedAndEmptyArePlatform()
    {
        await using var context = CreateContext();
        var categories = await context.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id);

        AssertOwner(OwnerType.Store, Store1, categories[SingleStoreCategory].OwnerType, categories[SingleStoreCategory].OwnerStoreId);
        AssertOwner(OwnerType.Platform, null, categories[MixedCategory].OwnerType, categories[MixedCategory].OwnerStoreId);
        AssertOwner(OwnerType.Platform, null, categories[EmptyCategory].OwnerType, categories[EmptyCategory].OwnerStoreId);
        // Only soft-deleted products -> counts as empty -> Platform.
        AssertOwner(OwnerType.Platform, null, categories[SoftDeletedOnlyCategory].OwnerType, categories[SoftDeletedOnlyCategory].OwnerStoreId);
    }

    [Fact]
    public async Task Backfill_IsIdempotent()
    {
        await using var context = CreateContext();
        var before = await SnapshotAsync(context);

        await context.Database.ExecuteSqlRawAsync(AddCatalogOwnership.BackfillSql);

        Assert.Equal(before, await SnapshotAsync(context));
    }

    [Fact]
    public async Task OwnerStoreIdIndexes_ArePartial()
    {
        await using var context = CreateContext();
        var defs = await context.Database.SqlQueryRaw<string>(
            "SELECT indexdef AS \"Value\" FROM pg_indexes WHERE indexname IN ('IX_Products_OwnerStoreId', 'IX_Categories_OwnerStoreId')").ToListAsync();
        Assert.Equal(2, defs.Count);
        Assert.All(defs, d => Assert.Contains("WHERE (\"OwnerStoreId\" IS NOT NULL)", d));
    }

    [Theory]
    [InlineData("Products", 1, false)]
    [InlineData("Products", 2, true)]
    [InlineData("Products", 3, true)]
    [InlineData("Categories", 1, false)]
    [InlineData("Categories", 2, true)]
    [InlineData("Categories", 3, false)]
    public async Task CheckConstraint_RejectsInvalidOwnerCombinations(string table, short ownerType, bool withStore)
    {
        await using var context = CreateContext();
        var id = table == "Products" ? MultiLinked : MixedCategory;
        var store = withStore ? (Guid?)Store2 : null;

        var exception = await Record.ExceptionAsync(() => table == "Products"
            ? context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Products\" SET \"OwnerType\" = {ownerType}, \"OwnerStoreId\" = {store} WHERE \"Id\" = {id}")
            : context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Categories\" SET \"OwnerType\" = {ownerType}, \"OwnerStoreId\" = {store} WHERE \"Id\" = {id}"));

        var postgres = Assert.IsType<PostgresException>(exception);
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgres.SqlState);
    }

    private static void AssertOwner(OwnerType expectedType, Guid? expectedStore, OwnerType type, Guid? store)
    {
        Assert.Equal(expectedType, type);
        Assert.Equal(expectedStore, store);
    }

    private static async Task<string> SnapshotAsync(PosDbContext context)
    {
        var products = await context.Products.AsNoTracking()
            .Select(p => new { p.Id, p.OwnerType, p.OwnerStoreId }).ToListAsync();
        var categories = await context.Categories.AsNoTracking()
            .Select(c => new { c.Id, c.OwnerType, c.OwnerStoreId }).ToListAsync();
        return string.Join("|", products.Concat(categories)
            .OrderBy(r => r.Id)
            .Select(r => $"{r.Id}:{(short)r.OwnerType}:{r.OwnerStoreId}"));
    }

    private static string GetMigrationBefore(PosDbContext context)
    {
        var migrations = context.Database.GetMigrations().ToList();
        var index = migrations.FindIndex(id => id.EndsWith(MigrationSuffix, StringComparison.Ordinal));
        Assert.True(index > 0, $"Migration '{MigrationSuffix}' not found in the assembly's migrations.");
        return migrations[index - 1];
    }

    private async Task SeedLegacyCatalogAsync()
    {
        // Products/Categories use raw SQL because ownership columns do not exist yet.
        // Stores also use raw SQL: later migrations (#1003a LegalHold) add columns the
        // current EF model expects, so EF insert against the pre-AddCatalogOwnership
        // schema would fail. StoreProducts are unchanged and can still use EF.
        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        foreach (var (id, name, address, subdomain) in new[]
                 {
                     (Store1, "Store 1", "Addr 1", "mig-729-one"),
                     (Store2, "Store 2", "Addr 2", "mig-729-two"),
                 })
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
                VALUES ({id}, {name}, {address}, {subdomain}, TRUE, {now}, {now})
                """);
        }

        foreach (var (id, name) in new[] { (SingleStoreCategory, "Single"), (MixedCategory, "Mixed"), (EmptyCategory, "Empty"), (SoftDeletedOnlyCategory, "SoftDeletedOnly") })
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO \"Categories\" (\"Id\", \"Name\", \"ParentCategoryId\") VALUES ({id}, {name}, NULL)");

        await InsertProductAsync(context, SingleLinked, "MIG729_1", SingleStoreCategory, now);
        await InsertProductAsync(context, MultiLinked, "MIG729_2", MixedCategory, now);
        await InsertProductAsync(context, Unlinked, "MIG729_3", MixedCategory, now);
        await InsertProductAsync(context, SingleLinkedInMixed, "MIG729_4", MixedCategory, now);
        await InsertProductAsync(context, ActivePlusInactiveLink, "MIG729_5", SingleStoreCategory, now);
        await InsertProductAsync(context, OnlyInactiveLink, "MIG729_6", MixedCategory, now);
        await InsertProductAsync(context, SoftDeletedOtherStore, "MIG729_7", SingleStoreCategory, now, isActive: false);
        await InsertProductAsync(context, SoftDeletedOnly, "MIG729_8", SoftDeletedOnlyCategory, now, isActive: false);

        await new TestDataBuilder()
            .WithStoreProduct(Store1, SingleLinked)
            .WithStoreProduct(Store1, MultiLinked)
            .WithStoreProduct(Store2, MultiLinked)
            .WithStoreProduct(Store1, SingleLinkedInMixed)
            .WithStoreProduct(Store1, ActivePlusInactiveLink)
            .WithStoreProduct(Store2, ActivePlusInactiveLink, isActive: false)
            .WithStoreProduct(Store2, OnlyInactiveLink, isActive: false)
            .WithStoreProduct(Store2, SoftDeletedOtherStore)
            .WithStoreProduct(Store1, SoftDeletedOnly)
            .SaveAsync(_connectionString);
    }

    private static Task InsertProductAsync(PosDbContext context, Guid id, string barcode, Guid categoryId, DateTime createdAt, bool isActive = true) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Products" ("Id", "Barcode", "Name", "Description", "UnitType", "TaxRate", "CategoryId", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ({id}, {barcode}, {barcode}, NULL, {(int)UnitType.Unit}, {0.21m}, {categoryId}, {isActive}, {createdAt}, {createdAt})
            """);

    private PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new PosDbContext(options);
    }
}

/// <summary>
/// DBA review of #800 (H1/M1), no database needed: the category backfill must aggregate
/// once (statistics refreshed + MATERIALIZED CTE) instead of a per-category nested loop,
/// and the migration must fail fast on lock contention.
/// </summary>
public class CatalogOwnershipMigrationShapeTests
{
    [Fact]
    public void Backfill_RefreshesStatisticsBeforeAnyUpdate_AndAggregatesOnce()
    {
        var sql = AddCatalogOwnership.BackfillSql;
        Assert.Contains("AS MATERIALIZED", sql, StringComparison.Ordinal);
        Assert.Contains("ANALYZE \"Products\"", sql, StringComparison.Ordinal);
        var productsUpdate = sql.IndexOf("UPDATE \"Products\"", StringComparison.Ordinal);
        Assert.True(productsUpdate > 0);
        foreach (var table in new[] { "Products", "StoreProducts", "Categories" })
        {
            var analyze = sql.IndexOf($"ANALYZE \"{table}\"", StringComparison.Ordinal);
            Assert.True(analyze >= 0 && analyze < productsUpdate, $"ANALYZE \"{table}\" must run before UPDATE \"Products\".");
        }
        Assert.True(productsUpdate < sql.IndexOf("UPDATE \"Categories\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Up_SetsLockTimeoutFirst()
    {
        var builder = new Microsoft.EntityFrameworkCore.Migrations.MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        var migration = new AddCatalogOwnership();
        typeof(AddCatalogOwnership)
            .GetMethod("Up", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(migration, [builder]);

        var first = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>(builder.Operations[0]);
        Assert.Contains("lock_timeout", first.Sql, StringComparison.Ordinal);
    }
}
