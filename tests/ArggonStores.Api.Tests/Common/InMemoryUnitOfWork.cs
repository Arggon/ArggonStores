using ArggonStores.Domain.Abstractions;
using ArggonStores.Infrastructure.Data;

namespace ArggonStores.Tests.Common;

/// <summary>
/// InMemory-compatible stand-in for <see cref="UnitOfWork"/>:
/// the InMemory provider does not support client-initiated transactions, so
/// <c>ExecuteInTransactionAsync</c> simply runs the operation without one.
/// Only use with <c>UseInMemoryDatabase</c> test factories.
/// </summary>
public sealed class InMemoryUnitOfWork(PosDbContext context) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => context.SaveChangesAsync(cancellationToken);

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
        => await operation(cancellationToken);
}
