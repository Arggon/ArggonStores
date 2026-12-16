using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Common;

public sealed class MigratedTemplateDatabaseTests
    : IClassFixture<PostgreSqlDatabaseFixture<MigratedTemplateDatabaseTests>>
{
    private readonly PostgreSqlDatabaseFixture<MigratedTemplateDatabaseTests> _fixture;

    public MigratedTemplateDatabaseTests(
        PostgreSqlDatabaseFixture<MigratedTemplateDatabaseTests> fixture) => _fixture = fixture;

    [Fact]
    public async Task TemplateAndClassDatabase_BothExist()
    {
        var template = await MigratedTemplateDatabase.TryEnsureAsync();
        Assert.Equal(MigratedTemplateDatabase.DatabaseName, template);

        await using var connection = new NpgsqlConnection(
            SharedPostgreSqlContainer.GetUnpooledConnectionString("postgres"));
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_database WHERE datname = ANY(@names);",
            connection);
        command.Parameters.AddWithValue("names", new[] { template!, _fixture.DatabaseName });
        Assert.Equal(2L, (long)(await command.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task ResetDatabaseAsync_ClearsSeededCategoryRow()
    {
        var categoryId = Guid.NewGuid();
        await using (var context = _fixture.CreateContext())
        {
            context.Categories.Add(new Category { Id = categoryId, Name = "Reset probe category" });
            await context.SaveChangesAsync();
            Assert.True(await context.Categories.AnyAsync(c => c.Id == categoryId));
        }

        await _fixture.ResetDatabaseAsync();

        await using var afterReset = _fixture.CreateContext();
        Assert.False(await afterReset.Categories.AnyAsync(c => c.Id == categoryId));
        Assert.Empty(await afterReset.Categories.ToListAsync());
    }

    [Fact]
    public async Task ResetDatabaseAsync_PreservesMerchantAgreementDocuments()
    {
        await using var context = _fixture.CreateContext();
        var documentsBefore = await context.MerchantAgreementDocuments.CountAsync();
        Assert.True(documentsBefore > 0);

        await _fixture.ResetDatabaseAsync();

        await using var afterReset = _fixture.CreateContext();
        Assert.Equal(documentsBefore, await afterReset.MerchantAgreementDocuments.CountAsync());
    }

    [Fact]
    public async Task ResetDatabaseAsync_ClearsGuardedPlatformAuditRow()
    {
        var audit = PlatformAudit.Create(
            DateTime.UtcNow,
            "reset-probe-oid",
            "reset-probe-tid",
            PlatformAudit.Actions.CatalogProductUpdate,
            PlatformAudit.ResourceTypes.Product,
            Guid.NewGuid().ToString(),
            authTime: null,
            amrSummary: null,
            acrsSummary: null,
            reason: "reset probe",
            correlationId: Guid.NewGuid(),
            beforeJson: null,
            afterJson: null);
        await using (var context = _fixture.CreateContext())
        {
            context.PlatformAudits.Add(audit);
            await context.SaveChangesAsync();
            Assert.True(await context.PlatformAudits.AnyAsync(a => a.Id == audit.Id));
        }

        await _fixture.ResetDatabaseAsync();

        await using var afterReset = _fixture.CreateContext();
        Assert.False(await afterReset.PlatformAudits.AnyAsync(a => a.Id == audit.Id));
        Assert.Equal(0, await afterReset.PlatformAudits.CountAsync());
    }
}
