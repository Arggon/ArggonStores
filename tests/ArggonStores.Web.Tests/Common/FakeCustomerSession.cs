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

    /// <summary>
    /// True while the last refresh failure was modeled as recoverable
    /// (<see cref="FailureIsRecoverable"/>): the session is kept
    /// (task-mid-session-refresh-csrf-signout classification) and — pinned by the
    /// checkout expired-token tests — an authenticated checkout must still demand an
    /// explicit guest confirmation instead of sending the un-renewed token
    /// (task-checkout-expired-token-guest-fallback).
    /// </summary>
    public bool IsRefreshFailureRecoverable { get; private set; }

    public int RefreshCalls { get; private set; }
    public bool SignedOut { get; private set; }
    public bool RefreshSucceeds { get; set; } = true;

    /// <summary>
    /// When true, a failed refresh keeps the session and reports the recoverable
    /// classification instead of signing out (the mid-session recoverable shape);
    /// the default models only terminal failures, so the pipeline keeps signing out.
    /// </summary>
    public bool FailureIsRecoverable { get; set; }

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
        // A fresh session starts clean (mirrors the real container).
        IsRefreshFailureRecoverable = false;
    }

    public void UpdateCustomer(CustomerDto customer) => Customer = customer;

    public Task<bool> TrySilentRefreshAsync(CancellationToken ct = default)
    {
        RefreshCalls++;
        if (!RefreshSucceeds)
        {
            if (FailureIsRecoverable)
            {
                // Recoverable classification: the session and its refresh cookie are
                // kept, only the notice is surfaced — never a sign-out.
                IsRefreshFailureRecoverable = true;
                RestoreStatus = CustomerSessionRestoreStatus.Failed;
                return Task.FromResult(false);
            }

            SignOut();
            return Task.FromResult(false);
        }

        IsRefreshFailureRecoverable = false;
        AccessToken = "fresh-token";
        return Task.FromResult(true);
    }

    public Task LogoutAsync(CancellationToken ct = default)
    {
        SignOut();
        return Task.CompletedTask;
    }

    public void SignOut()
    {
        AccessToken = null;
        Customer = null;
        IsAuthenticated = false;
        SignedOut = true;
    }
}
