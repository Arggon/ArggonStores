namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Test double for the session hint cookie probe (bug-storefront-session-budgets-lockout).
/// Defaults to "no hint" (guest) so a test that does not care about the bootstrap can
/// never accidentally issue the refresh exchange; flip <see cref="HasHint"/> to exercise
/// the restore path.
/// </summary>
public sealed class FakeSessionHint : ISessionHint
{
    public FakeSessionHint(bool hasHint = false) => HasHint = hasHint;

    public bool HasHint { get; set; }

    /// <summary>Number of hint reads, so tests can prove the guest path was taken.</summary>
    public int Reads { get; private set; }

    public ValueTask<bool> HasSessionHintAsync()
    {
        Reads++;
        return ValueTask.FromResult(HasHint);
    }
}
