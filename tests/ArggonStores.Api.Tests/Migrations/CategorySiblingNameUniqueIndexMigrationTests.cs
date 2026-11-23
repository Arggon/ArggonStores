using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArggonStores.Tests.Migrations;










public class CategorySiblingNameUniqueIndexMigrationTests : IAsyncLifetime
{
    private const string IndexMigrationSuffix = "AddCategorySiblingNameUniqueIndex";
    private const string DatabaseName = "category_sibling_name_migration_tests";



    private static readonly Guid _legacyRootAId = Guid.Parse("10000000-0000-0000-0000-00000000000a");
    private static readonly Guid _legacyRootCId = Guid.Parse("10000000-0000-0000-0000-00000000000c");
    private static readonly Guid _oldChildUnderAId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid _oldChildUnderCId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid _untouchedCategoryId = Guid.Parse("30000000-0000-0000-0000-000000000003");
    private static readonly Guid _productOnChildUnderAId = Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly Guid _productOnChildUnderCId = Guid.Parse("40000000-0000-0000-0000-000000000002");

    private string _connectionString = null!;

    public async Task InitializeAsync()
    {
        SharedPostgreSqlContainer.Retain();
        try
        {
            _connectionString = SharedPostgreSqlContainer.GetConnectionString(DatabaseName);

            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();


            await context.Database.MigrateAsync(GetMigrationBeforeIndex(context));

            await SeedDuplicateSiblingsAsync();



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
    public async Task Merge_KeepsLowestIdSibling_PerDuplicateGroup()
    {
        await using var context = CreateContext();

        var categories = await context.Categories.AsNoTracking().ToListAsync();



        Assert.Equal(3, categories.Count);

        var legacy = Assert.Single(categories, c => c.Name.Equals("Legacy", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(_legacyRootAId, legacy.Id);
        Assert.Null(legacy.ParentCategoryId);
    }

    [Fact]
    public async Task Merge_ReparentsProducts_OfDeletedSiblingsOntoTheKeeper()
    {
        await using var context = CreateContext();

        var products = await context.Products.AsNoTracking()
            .Where(p => p.Id == _productOnChildUnderAId || p.Id == _productOnChildUnderCId)
            .ToListAsync();

        Assert.Equal(2, products.Count);

        Assert.All(products, p => Assert.Equal(_oldChildUnderAId, p.CategoryId));
    }

    [Fact]
    public async Task Merge_CollapsesChildrenThatBecomeSiblingsAfterTheirParentsMerge()
    {



        await using var context = CreateContext();

        var olds = await context.Categories.AsNoTracking()
            .Where(c => c.Name == "Old")
            .ToListAsync();

        var kept = Assert.Single(olds);
        Assert.Equal(_oldChildUnderAId, kept.Id);
        Assert.Equal(_legacyRootAId, kept.ParentCategoryId);
    }

    [Fact]
    public async Task Merge_LeavesNonDuplicateCategoriesUntouched()
    {
        await using var context = CreateContext();

        var untouched = await context.Categories.AsNoTracking()
            .SingleAsync(c => c.Id == _untouchedCategoryId);

        Assert.Equal("Other", untouched.Name);
        Assert.Null(untouched.ParentCategoryId);
    }

    [Fact]
    public async Task AfterMigration_TheUniqueIndexRejectsDuplicateSiblings()
    {
        await using var context = CreateContext();

        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "LEGACY" });
        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "legacy" });

        var exception = await Record.ExceptionAsync(() => context.SaveChangesAsync());

        Assert.NotNull(exception);
        Assert.IsType<DbUpdateException>(exception);
    }

    private static string GetMigrationBeforeIndex(PosDbContext context)
    {
        var migrations = context.Database.GetMigrations().ToList();
        var index = migrations.FindIndex(id =>
            id.EndsWith(IndexMigrationSuffix, StringComparison.Ordinal));

        Assert.True(index > 0, $"Migration '{IndexMigrationSuffix}' not found in the assembly's migrations.");
        return migrations[index - 1];
    }

    private async Task SeedDuplicateSiblingsAsync()
    {



        await using var context = CreateContext();

        var now = DateTime.UtcNow;
        await InsertCategoryAsync(context, _legacyRootAId, "Legacy", null);
        await InsertCategoryAsync(context, _legacyRootCId, "legacy", null);
        await InsertCategoryAsync(context, _oldChildUnderAId, "Old", _legacyRootAId);
        await InsertCategoryAsync(context, _oldChildUnderCId, "Old", _legacyRootCId);
        await InsertCategoryAsync(context, _untouchedCategoryId, "Other", null);
        await InsertProductAsync(context, _productOnChildUnderAId, "MIG_TEST_001", "Product A", _oldChildUnderAId, now);
        await InsertProductAsync(context, _productOnChildUnderCId, "MIG_TEST_002", "Product C", _oldChildUnderCId, now);
    }

    private static Task InsertCategoryAsync(PosDbContext context, Guid id, string name, Guid? parentCategoryId) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO \"Categories\" (\"Id\", \"Name\", \"ParentCategoryId\") VALUES ({id}, {name}, {parentCategoryId})");

    private static Task InsertProductAsync(PosDbContext context, Guid id, string barcode, string name, Guid categoryId, DateTime createdAt) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Products" ("Id", "Barcode", "Name", "Description", "UnitType", "TaxRate", "CategoryId", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ({id}, {barcode}, {name}, NULL, {(int)UnitType.Unit}, {0.08m}, {categoryId}, TRUE, {createdAt}, {createdAt})
            """);

    private PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new PosDbContext(options);
    }
}
