using ArggonStores.Application.Cart;

namespace ArggonStores.Tests.Common;








public sealed class CartUpsertGate : ICartUpsertBarrier
{
    private const int ArrivalTimeoutSeconds = 10;

    private readonly object _gate = new();
    private Barrier? _barrier;


    public void Arm(int participants = 2)
    {
        lock (_gate)
        {
            _barrier = new Barrier(participants);
        }
    }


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
