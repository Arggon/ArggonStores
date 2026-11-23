namespace ArggonStores.Application.Cart;










public interface ICartUpsertBarrier
{




    Task WaitAsync(CancellationToken cancellationToken);
}




public sealed class NoopCartUpsertBarrier : ICartUpsertBarrier
{
    public Task WaitAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
