namespace ArggonStores.Web.Tests.Common;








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









    public bool IsRefreshFailureRecoverable { get; private set; }

    public int RefreshCalls { get; private set; }
    public bool SignedOut { get; private set; }
    public bool RefreshSucceeds { get; set; } = true;






    public bool FailureIsRecoverable { get; set; }


    public string? CsrfToken { get; set; }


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
