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
    public async Task ResetDatabaseAsync_ReturnsDatabaseToPristineState()
    {
        var categoryId = Guid.NewGuid();
        await using (var connection = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await connection.OpenAsync();
            await using var insert = new NpgsqlCommand(
                "INSERT INTO \"Categories\" (\"Id\", \"Name\", \"OwnerType\") VALUES (@id, @name, 0);",
                connection);
            insert.Parameters.AddWithValue("id", categoryId);
            insert.Parameters.AddWithValue("name", "Reset probe category");
            await insert.ExecuteNonQueryAsync();
        }

        await _fixture.ResetDatabaseAsync();

        await using var afterReset = new NpgsqlConnection(_fixture.ConnectionString);
        await afterReset.OpenAsync();
        await using var categories = new NpgsqlCommand("SELECT count(*) FROM \"Categories\";", afterReset);
        Assert.Equal(0L, (long)(await categories.ExecuteScalarAsync())!);
        await using var documents = new NpgsqlCommand("SELECT count(*) FROM \"MerchantAgreementDocuments\";", afterReset);
        Assert.Equal(0L, (long)(await documents.ExecuteScalarAsync())!);
        await using var audits = new NpgsqlCommand("SELECT count(*) FROM \"PlatformAudits\";", afterReset);
        Assert.Equal(0L, (long)(await audits.ExecuteScalarAsync())!);
    }
}
