using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;
































public class CustomerSessionState : CustomerHttpService, ICustomerSessionState


{






    private const string CrossTabRefreshLockName = "arggonstores:auth:customer-refresh";





    public const string DefaultRestoreErrorMessage =
        "No pudimos restaurar tu sesión. Revisá tu conexión e intentalo de nuevo.";

    public CustomerSessionState(
        HttpClient httpClient,
        JsonSerializerOptions jsonOptions,
        ILogger<CustomerSessionState> logger,
        ISessionHint sessionHint,
        ICrossTabLockService crossTabLock)
        : base(httpClient, jsonOptions, logger)
    {
        _sessionHint = sessionHint;
        _crossTabLock = crossTabLock;
    }

    private readonly ISessionHint _sessionHint;
    private readonly ICrossTabLockService _crossTabLock;

    protected override string? GetBearerToken() => AccessToken;

    protected override async Task<string?> ResolveCsrfTokenAsync(CancellationToken ct)
        => await ResolveRequiredCsrfTokenAsync(IsAuthenticated, ct);

    public bool IsAuthenticated { get; private set; }

    public CustomerDto? Customer { get; private set; }

    public string? AccessToken { get; private set; }

    public CustomerSessionRestoreStatus RestoreStatus { get; private set; } = CustomerSessionRestoreStatus.NotAttempted;

    public string? RestoreError { get; private set; }

    public event Action? OnChange;

    private bool _initialized;



    private readonly SemaphoreSlim _restoreLock = new(1, 1);

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;

        await RestoreSessionAsync();
    }

    public async Task RetryRestoreAsync()
    {




        if (RestoreStatus != CustomerSessionRestoreStatus.Failed)
            return;

        await _restoreLock.WaitAsync();
        try
        {

            if (RestoreStatus != CustomerSessionRestoreStatus.Failed)
                return;

            await RestoreSessionAsync();
        }
        finally
        {
            _restoreLock.Release();
        }
    }







    private async Task RestoreSessionAsync()
    {




        if (!await _sessionHint.HasSessionHintAsync())
        {
            SetRestoreOutcome(CustomerSessionRestoreStatus.Guest, error: null);
            return;
        }

        try
        {


            AntiforgeryFetch csrf = default;










            var response = await _crossTabLock.ExecuteWithLockAsync(
                CrossTabRefreshLockName,
                async () =>
                {
                    csrf = await FetchAntiforgeryTokenAsync(authenticated: false);
                    if (csrf.Token is null)
                        return null;

                    return await SendAsync(
                        HttpMethod.Post,
                        "api/account/refresh",
                        JsonContent.Create(new object(), options: JsonOptions),
                        csrfToken: csrf.Token);
                });

            if (response is null)
            {



                Logger.LogWarning("Customer session restore paused: {Reason}", csrf.FailureMessage ?? "no antiforgery token");
                SetRestoreOutcome(CustomerSessionRestoreStatus.Failed, csrf.FailureMessage ?? DefaultRestoreErrorMessage);
                return;
            }
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {


                SetRestoreOutcome(CustomerSessionRestoreStatus.Guest, error: null);
                return;
            }

            if (!response.IsSuccessStatusCode)
            {
                Logger.LogWarning("Customer session refresh answered {StatusCode}", response.StatusCode);
                SetRestoreOutcome(
                    CustomerSessionRestoreStatus.Failed,
                    await ReadServerErrorMessageAsync(response, ct: default) ?? DefaultRestoreErrorMessage);
                return;
            }

            var refresh = await ReadAsync<CustomerRefreshResponse>(response);
            if (refresh?.AccessToken is null or "")
            {
                SetRestoreOutcome(CustomerSessionRestoreStatus.Failed, DefaultRestoreErrorMessage);
                return;
            }



            _refreshFailureRecoverable = false;
            AccessToken = refresh.AccessToken;
            Customer = refresh.Customer;

            try
            {


                var me = await GetMeAsync();
                Customer = me ?? Customer;
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "GET /api/account/me failed after customer refresh; using the refresh payload profile.");
            }

            IsAuthenticated = true;
            SetRestoreOutcome(CustomerSessionRestoreStatus.Authenticated, error: null);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Customer session bootstrap failed; offering a retry instead of the guest gate.");
            SetRestoreOutcome(CustomerSessionRestoreStatus.Failed, DefaultRestoreErrorMessage);
        }
    }

    private void SetRestoreOutcome(CustomerSessionRestoreStatus status, string? error)
    {
        RestoreStatus = status;
        RestoreError = error;
        NotifyStateChanged();
    }







    private async Task<string> ResolveRequiredCsrfTokenAsync(bool authenticated, CancellationToken ct)
    {
        var csrf = await FetchAntiforgeryTokenAsync(authenticated, ct);
        if (csrf.Token is null)
            throw new CustomerCsrfUnavailableException(csrf.FailureMessage ?? CustomerHttpService.CsrfUnavailableMessage);
        return csrf.Token;
    }

    public async Task<string?> GetAntiforgeryTokenAsync(CancellationToken ct = default)
        => await ResolveRequiredCsrfTokenAsync(IsAuthenticated, ct);

    public void ApplySignIn(string accessToken, CustomerDto customer)
    {
        AccessToken = accessToken;
        Customer = customer;
        IsAuthenticated = true;


        _refreshFailureRecoverable = false;
        RestoreStatus = CustomerSessionRestoreStatus.Authenticated;
        RestoreError = null;
        NotifyStateChanged();
    }

    public void UpdateCustomer(CustomerDto customer)
    {
        Customer = customer;
        NotifyStateChanged();
    }





    private readonly SemaphoreSlim _refreshLock = new(1, 1);








    private volatile bool _refreshFailureRecoverable;


    public bool IsRefreshFailureRecoverable => _refreshFailureRecoverable;



    Task<bool> ICustomerSessionState.TrySilentRefreshAsync(CancellationToken ct)
        => TrySilentRefreshAsync(ct);

    protected override Task<bool> RefreshOnUnauthorizedAsync(CancellationToken ct)
        => TrySilentRefreshAsync(ct);

    public async Task<bool> TrySilentRefreshAsync(CancellationToken ct)
    {
        var observedToken = AccessToken;
        if (string.IsNullOrEmpty(observedToken))
            return false;







        return await _crossTabLock.ExecuteWithLockAsync(
            CrossTabRefreshLockName,
            () => TrySilentRefreshUnderMutexAsync(observedToken, ct));
    }





    private async Task<bool> TrySilentRefreshUnderMutexAsync(string observedToken, CancellationToken ct)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {

            if (!string.Equals(AccessToken, observedToken, StringComparison.Ordinal))
                return true;



            _refreshFailureRecoverable = false;

            var response = await ExchangeRefreshAsync(ct);





            if (IsCsrfShapedFailure(response))
                response = await ExchangeRefreshAsync(ct);

            if (response is null || !response.IsSuccessStatusCode)
            {
                if (response?.StatusCode == HttpStatusCode.Unauthorized)
                {



                    SignOut();
                    return false;
                }





                await ReportRecoverableRefreshFailureAsync(response, ct);
                return false;
            }

            var refresh = await ReadAsync<CustomerRefreshResponse>(response);
            if (refresh?.AccessToken is null or "")
            {


                await ReportRecoverableRefreshFailureAsync(response, ct);
                return false;
            }

            AccessToken = refresh.AccessToken;
            Customer = refresh.Customer;
            RestoreStatus = CustomerSessionRestoreStatus.Authenticated;
            RestoreError = null;
            NotifyStateChanged();
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {



            _refreshFailureRecoverable = true;
            Logger.LogWarning(ex, "Mid-session customer refresh could not reach the API; keeping the session with a recoverable notice.");
            RestoreStatus = CustomerSessionRestoreStatus.Failed;
            RestoreError = DefaultRestoreErrorMessage;
            NotifyStateChanged();
            return false;
        }
        finally
        {
            _refreshLock.Release();
        }
    }






    private async Task<HttpResponseMessage?> ExchangeRefreshAsync(CancellationToken ct)
    {
        var csrf = await FetchAntiforgeryTokenAsync(authenticated: true, ct);
        if (csrf.Token is null)
            return null;

        return await SendAsync(
            HttpMethod.Post,
            "api/account/refresh",
            JsonContent.Create(new object(), options: JsonOptions),
            csrfToken: csrf.Token);
    }







    private static bool IsCsrfShapedFailure(HttpResponseMessage? response) =>
        response is null || response.StatusCode == HttpStatusCode.BadRequest;









    private async Task ReportRecoverableRefreshFailureAsync(HttpResponseMessage? response, CancellationToken ct)
    {
        _refreshFailureRecoverable = true;
        var message = response is null ? null : await ReadServerErrorMessageAsync(response, ct);
        Logger.LogWarning("Mid-session customer refresh deferred (recoverable): {Reason}", message ?? "transient failure");
        RestoreStatus = CustomerSessionRestoreStatus.Failed;
        RestoreError = message ?? DefaultRestoreErrorMessage;
        NotifyStateChanged();
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try
        {




            if (IsAuthenticated && !string.IsNullOrEmpty(AccessToken))
                await RevokeServerSessionAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {


            Logger.LogWarning(ex, "Customer logout could not reach the API; continuing local sign-out");
        }
        finally
        {
            SignOut();
        }
    }







    private async Task RevokeServerSessionAsync(CancellationToken ct)
    {
        var response = await SendAsync(HttpMethod.Post, "api/account/logout", content: null, ct);
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning(
                "Customer logout answered {StatusCode}; the local session is still cleared",
                (int)response.StatusCode);
        }
    }

    public void SignOut()
    {
        var alreadyGuest = !IsAuthenticated && AccessToken is null && Customer is null;


        if (alreadyGuest && RestoreStatus != CustomerSessionRestoreStatus.Failed)
            return;

        AccessToken = null;
        Customer = null;
        IsAuthenticated = false;
        RestoreStatus = CustomerSessionRestoreStatus.Guest;
        RestoreError = null;
        NotifyStateChanged();
    }







    protected override Task HandleSessionExpiredAsync(CancellationToken ct)
    {
        if (!_refreshFailureRecoverable)
            SignOut();
        return Task.CompletedTask;
    }



    private void NotifyStateChanged() => GuardedOnChange.Invoke(OnChange, Logger, nameof(CustomerSessionState));






    private async Task<AntiforgeryFetch> FetchAntiforgeryTokenAsync(bool authenticated, CancellationToken ct = default)
    {


        var response = await SendAsync(HttpMethod.Get, "api/account/antiforgery/token", content: null, ct: ct, accessToken: authenticated ? AccessToken : null, csrfToken: "");
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning("Antiforgery bootstrap answered {StatusCode}", response.StatusCode);
            return new AntiforgeryFetch(
                Token: null,
                FailureMessage: await ReadServerErrorMessageAsync(response, ct));
        }

        var token = (await ReadAsync<AntiforgeryTokenResponse>(response, ct))?.Token;
        return string.IsNullOrEmpty(token)
            ? new AntiforgeryFetch(null, FailureMessage: null)
            : new AntiforgeryFetch(token, FailureMessage: null);
    }


    private readonly record struct AntiforgeryFetch(string? Token, string? FailureMessage);

    private async Task<CustomerDto?> GetMeAsync()
    {
        var response = await SendAsync(HttpMethod.Get, "api/account/me", content: null);
        if (!response.IsSuccessStatusCode)
            return null;
        return await ReadAsync<CustomerDto>(response);
    }
}





public static class AccountHeaderNames
{
    public const string Antiforgery = "X-CSRF-TOKEN";
}
