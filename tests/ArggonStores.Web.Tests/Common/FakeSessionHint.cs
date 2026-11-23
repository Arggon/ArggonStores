namespace ArggonStores.Web.Tests.Common;







public sealed class FakeSessionHint : ISessionHint
{
    public FakeSessionHint(bool hasHint = false) => HasHint = hasHint;

    public bool HasHint { get; set; }


    public int Reads { get; private set; }

    public ValueTask<bool> HasSessionHintAsync()
    {
        Reads++;
        return ValueTask.FromResult(HasHint);
    }
}
