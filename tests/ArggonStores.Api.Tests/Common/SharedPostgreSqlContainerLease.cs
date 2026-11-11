namespace ArggonStores.Tests.Common;

/// <summary>
/// Class fixture that holds one <see cref="SharedPostgreSqlContainer"/> retain lease for a test
/// class that uses the shared container directly (without <see cref="PostgreSqlDatabaseFixture{TTestClass}"/>).
/// Without a lease, the last release by another fixture disposes the container mid-test
/// (CI build 1175: Npgsql EndOfStreamException / empty psql output in DbCheckScriptsTests).
/// </summary>
public sealed class SharedPostgreSqlContainerLease : IAsyncLifetime
{
    public Task InitializeAsync()
    {
        SharedPostgreSqlContainer.Retain();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => SharedPostgreSqlContainer.ReleaseAsync();
}
