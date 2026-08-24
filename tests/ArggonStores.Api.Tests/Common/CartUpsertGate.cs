using ArggonStores.Application.Cart;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Test-only <see cref="ICartUpsertBarrier"/> that can be armed with a
/// <see cref="Barrier"/> so two concurrent cart upserts rendezvous at the
/// optimistic-concurrency <c>SaveChanges</c> point before either commits. When
/// not armed it behaves like the production no-op, so it is safe to register for
/// the whole test class and arm only around the concurrency test.
/// </summary>
public sealed class CartUpsertGate : ICartUpsertBarrier
{
    private const int ArrivalTimeoutSeconds = 10;

    private readonly object _gate = new();
    private Barrier? _barrier;

    /// <summary>Arms the gate with a new barrier for <paramref name="participants"/> concurrent upserts.</summary>
    public void Arm(int participants = 2)
    {
        lock (_gate)
        {
            _barrier = new Barrier(participants);
        }
    }

    /// <summary>Disarms the gate; subsequent <see cref="WaitAsync"/> calls become no-ops.</summary>
    public void Disarm()
    {
        lock (_gate)
        {
            _barrier = null;
        }
    }

    public Task WaitAsync(CancellationToken cancellationToken)
    {
        Barrier? barrier;
        lock (_gate)
        {
            barrier = _barrier;
        }

        if (barrier is null)
            return Task.CompletedTask;

        barrier.SignalAndWait(TimeSpan.FromSeconds(ArrivalTimeoutSeconds));
        return Task.CompletedTask;
    }
}
