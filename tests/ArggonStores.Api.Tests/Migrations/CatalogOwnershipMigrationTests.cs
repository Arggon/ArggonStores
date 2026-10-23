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
/// product is Store-owned only when exactly one store links it; multi-store and unlinked
/// products are Platform. A category is Store-owned only when all its products belong to
/// one store; mixed and empty categories are Platform. The CHECK constraint must reject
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

    private string _connectionString = null!;

    public async Task InitializeAsync()
    {
        _connectionString = SharedPostgreSqlContainer.GetConnectionString(DatabaseName);

        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync(GetMigrationBefore(context));
        await SeedLegacyCatalogAsync();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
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
    }

    [Fact]
    public async Task Backfill_Categories_SingleStoreIsStoreOwned_MixedAndEmptyArePlatform()
    {
        await using var context = CreateContext();
        var categories = await context.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id);

        AssertOwner(OwnerType.Store, Store1, categories[SingleStoreCategory].OwnerType, categories[SingleStoreCategory].OwnerStoreId);
        AssertOwner(OwnerType.Platform, null, categories[MixedCategory].OwnerType, categories[MixedCategory].OwnerStoreId);
        AssertOwner(OwnerType.Platform, null, categories[EmptyCategory].OwnerType, categories[EmptyCategory].OwnerStoreId);
    }

    [Fact]
    public async Task Backfill_IsIdempotent()
    {
        await using var context = CreateContext();
        var before = await SnapshotAsync(context);

        await context.Database.ExecuteSqlRawAsync(AddCatalogOwnership.BackfillSql);

        Assert.Equal(before, await SnapshotAsync(context));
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
        // Stores and StoreProducts are unchanged by the migration, so the EF model can
        // seed them; Products/Categories use raw SQL because the new columns do not exist yet.
        await new TestDataBuilder()
            .WithStore(Store1, "Store 1", "Addr 1", "mig-729-one")
            .WithStore(Store2, "Store 2", "Addr 2", "mig-729-two")
            .SaveAsync(_connectionString);

        await using var context = CreateContext();
        var now = DateTime.UtcNow;
        foreach (var (id, name) in new[] { (SingleStoreCategory, "Single"), (MixedCategory, "Mixed"), (EmptyCategory, "Empty") })
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO \"Categories\" (\"Id\", \"Name\", \"ParentCategoryId\") VALUES ({id}, {name}, NULL)");

        await InsertProductAsync(context, SingleLinked, "MIG729_1", SingleStoreCategory, now);
        await InsertProductAsync(context, MultiLinked, "MIG729_2", MixedCategory, now);
        await InsertProductAsync(context, Unlinked, "MIG729_3", MixedCategory, now);
        await InsertProductAsync(context, SingleLinkedInMixed, "MIG729_4", MixedCategory, now);

        await new TestDataBuilder()
            .WithStoreProduct(Store1, SingleLinked)
            .WithStoreProduct(Store1, MultiLinked)
            .WithStoreProduct(Store2, MultiLinked)
            .WithStoreProduct(Store1, SingleLinkedInMixed)
            .SaveAsync(_connectionString);
    }

    private static Task InsertProductAsync(PosDbContext context, Guid id, string barcode, Guid categoryId, DateTime createdAt) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Products" ("Id", "Barcode", "Name", "Description", "UnitType", "TaxRate", "CategoryId", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ({id}, {barcode}, {barcode}, NULL, {(int)UnitType.Unit}, {0.21m}, {categoryId}, TRUE, {createdAt}, {createdAt})
            """);

    private PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new PosDbContext(options);
    }
}
