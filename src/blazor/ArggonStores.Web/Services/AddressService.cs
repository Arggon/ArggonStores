using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Account;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;

/// <summary>
/// Client for the customer saved-address book (openspec add-customer-checkout-profile,
/// task 2.3). Request building (browser credentials, bearer token, antiforgery header)
/// and error surfacing (<see cref="CustomerApiException"/>) are shared through
/// <see cref="CustomerHttpService"/>.
/// </summary>
public class AddressService(
    HttpClient httpClient,
    ICustomerSessionState customerSession,
    JsonSerializerOptions jsonOptions,
    ILogger<AddressService> logger
) : CustomerHttpService(httpClient, jsonOptions, logger), IAddressService
{
    protected override string? GetBearerToken() => customerSession.AccessToken;

    protected override Task<string?> ResolveCsrfTokenAsync(CancellationToken ct)
        => customerSession.GetAntiforgeryTokenAsync(ct);

    // Silent 401 handling (spec-session-persistence-100 contract, customer variant):
    // a mid-session expiry repairs itself through the session's single-flight refresh.
    protected override Task<bool> RefreshOnUnauthorizedAsync(CancellationToken ct)
        => customerSession.TrySilentRefreshAsync(ct);

    protected override Task HandleSessionExpiredAsync(CancellationToken ct)
    {
        // A refresh failure the session classified recoverable (stale/unavailable CSRF
        // pair, rate limit, server or network error — the refresh cookie is still
        // valid) must not tear the session down (task-mid-session-refresh-csrf-signout):
        // only a genuine rejection of the refresh token ends the session.
        if (!customerSession.IsRefreshFailureRecoverable)
            customerSession.SignOut();
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<CustomerAddressDto>> GetAddressesAsync(CancellationToken ct = default)
    {
        var response = await SendAsync(HttpMethod.Get, "api/account/addresses", content: null, ct);
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning("GET /api/account/addresses returned {StatusCode}", response.StatusCode);
            return [];
        }

        var addresses = await ReadAsync<List<CustomerAddressDto>>(response, ct);
        return addresses ?? [];
    }

    public Task<CustomerAddressDto> CreateAsync(CustomerAddressRequest request, CancellationToken ct = default)
        => PostAndReadAsync(HttpMethod.Post, "api/account/addresses", JsonContent.Create(request, options: JsonOptions), "No se pudo guardar la dirección.", ct);

    public async Task SetDefaultAsync(Guid addressId, CancellationToken ct = default)
    {
        var response = await SendAsync(HttpMethod.Put, $"api/account/addresses/{addressId}/default", content: null, ct);
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning("PUT /api/account/addresses/{AddressId}/default returned {StatusCode}", addressId, response.StatusCode);
            throw new CustomerApiException(await ReadServerErrorMessageAsync(response, ct) ?? "No se pudo establecer la dirección predeterminada.");
        }
    }

    public Task<CustomerAddressDto> UpdateAsync(Guid addressId, CustomerAddressRequest request, CancellationToken ct = default)
        => PostAndReadAsync(HttpMethod.Put, $"api/account/addresses/{addressId}", JsonContent.Create(request, options: JsonOptions), "No se pudo actualizar la dirección.", ct);

    public async Task DeleteAsync(Guid addressId, CancellationToken ct = default)
    {
        var response = await SendAsync(HttpMethod.Delete, $"api/account/addresses/{addressId}", content: null, ct);
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogWarning("DELETE /api/account/addresses/{AddressId} returned {StatusCode}", addressId, response.StatusCode);
            throw new CustomerApiException(await ReadServerErrorMessageAsync(response, ct) ?? "No se pudo eliminar la dirección.");
        }
    }

    private async Task<CustomerAddressDto> PostAndReadAsync(HttpMethod method, string endpoint, HttpContent content, string fallbackError, CancellationToken ct)
    {
        var response = await SendAsync(method, endpoint, content, ct);
        if (response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK)
        {
            var created = await ReadAsync<CustomerAddressDto>(response, ct);
            if (created != null)
                return created;
        }

        Logger.LogWarning("{Method} {Endpoint} returned {StatusCode}", method.Method, endpoint, response.StatusCode);
        throw new CustomerApiException(await ReadServerErrorMessageAsync(response, ct) ?? fallbackError);
    }
}
