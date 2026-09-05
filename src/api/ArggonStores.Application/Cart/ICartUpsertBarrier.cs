namespace ArggonStores.Application.Cart;

/// <summary>
/// Optional synchronization seam used by <see cref="CartService.UpsertCartAsync"/>
/// before the optimistic-concurrency write (the guarded cart-row update on the
/// update path, or <c>SaveChanges</c> on the create path). Production registers
/// the no-op implementation, so the hot path is unchanged. Integration tests
/// substitute a barrier that forces two concurrent upserts of the same cart to
/// rendezvous at the commit point, making the concurrency-token race
/// deterministic instead of timing-dependent.
/// </summary>
public interface ICartUpsertBarrier
{
    /// <summary>
    /// Blocks until all participants of the current barrier have arrived (no-op
    /// when no barrier is armed).
    /// </summary>
    Task WaitAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Default production implementation: does not synchronize anything.
/// </summary>
public sealed class NoopCartUpsertBarrier : ICartUpsertBarrier
{
    public Task WaitAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
