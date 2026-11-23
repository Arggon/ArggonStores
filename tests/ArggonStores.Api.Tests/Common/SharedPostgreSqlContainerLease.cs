namespace ArggonStores.Tests.Common;







public sealed class SharedPostgreSqlContainerLease : IAsyncLifetime
{
    public Task InitializeAsync()
    {
        SharedPostgreSqlContainer.Retain();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => SharedPostgreSqlContainer.ReleaseAsync();
}
