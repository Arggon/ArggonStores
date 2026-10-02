namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Reusable <see cref="ICustomerSessionState"/> stand-in for service-level tests: the
/// silent-refresh contract tests (token flips, sign-out tracking) and the customer HTTP
/// pipeline tests (antiforgery resolution per method). The refresh behaviour is driven by
/// <see cref="RefreshSucceeds"/>; <see cref="CsrfToken"/> drives
/// <see cref="GetAntiforgeryTokenAsync"/> (null models an exhausted antiforgery budget).
/// </summary>
public sealed class FakeCustomerSession : ICustomerSessionState
{
    public FakeCustomerSession(string? initialToken = null, string? csrfToken = "csrf")
    {
        AccessToken = initialToken;
        CsrfToken = csrfToken;
        IsAuthenticated = initialToken is not null;
    }

    public bool IsAuthenticated { get; private set; }
    public CustomerDto? Customer { get; private set; } = new() { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane" };
    public string? AccessToken { get; set; }
    public CustomerSessionRestoreStatus RestoreStatus { get; private set; } = CustomerSessionRestoreStatus.Guest;
    public string? RestoreError => null;

    /// <summary>The fake models only terminal refresh failures, so the pipeline keeps signing out.</summary>
    public bool IsRefreshFailureRecoverable => false;

    public int RefreshCalls { get; private set; }
    public bool SignedOut { get; private set; }
    public bool RefreshSucceeds { get; set; } = true;

    /// <summary>Token returned by <see cref="GetAntiforgeryTokenAsync"/>; null models a failed bootstrap.</summary>
    public string? CsrfToken { get; set; }

    /// <summary>Number of antiforgery resolutions, so tests can prove reads skip them.</summary>
    public int CsrfCalls { get; private set; }

#pragma warning disable CS0067
    public event Action? OnChange;
#pragma warning restore CS0067

    public Task InitializeAsync() => Task.CompletedTask;
    public Task RetryRestoreAsync() => Task.CompletedTask;

    public Task<string?> GetAntiforgeryTokenAsync(CancellationToken ct = default)
    {
        CsrfCalls++;
        return Task.FromResult(CsrfToken);
    }

    public void ApplySignIn(string accessToken, CustomerDto customer)
    {
        AccessToken = accessToken;
        Customer = customer;
        IsAuthenticated = true;
    }

    public void UpdateCustomer(CustomerDto customer) => Customer = customer;

    public Task<bool> TrySilentRefreshAsync(CancellationToken ct = default)
    {
        RefreshCalls++;
        if (!RefreshSucceeds)
        {
            SignOut();
            return Task.FromResult(false);
        }

        AccessToken = "fresh-token";
        return Task.FromResult(true);
    }

    public void SignOut()
    {
        AccessToken = null;
        Customer = null;
        IsAuthenticated = false;
        SignedOut = true;
    }
}
