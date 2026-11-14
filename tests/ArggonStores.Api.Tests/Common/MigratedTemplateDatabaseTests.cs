using Npgsql;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Guards the template-database plumbing: the run's template must build and migrate once, and
/// a fixture-created class database must exist next to it. If the template were silently
/// unusable, this test would fail instead of the suite quietly degrading to per-class
/// migrations (the fixture's own fallback remains for clone-time surprises).
/// </summary>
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
}
