using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;

/// <summary>
/// Client for the customer account endpoints used by the accounts-host pages (openspec
/// add-customer-checkout-profile, tasks 3.1–3.4). Request building (browser credentials,
/// bearer token, antiforgery header) and error surfacing (<see cref="CustomerApiException"/>)
/// are shared through <see cref="CustomerHttpService"/>.
/// </summary>
public class CustomerAccountClient(
    HttpClient httpClient,
    ICustomerSessionState customerSession,
    JsonSerializerOptions jsonOptions,
    ILogger<CustomerAccountClient> logger
) : CustomerHttpService(httpClient, jsonOptions, logger), ICustomerAccountClient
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

    public Task<CustomerDto> UpdateProfileAsync(CustomerProfileUpdateRequest request, CancellationToken ct = default)
        => SendAndReadOkAsync<CustomerDto>(HttpMethod.Put, "api/account/profile", JsonContent.Create(request, options: JsonOptions), "No se pudo actualizar el perfil.", ct);

    public async Task ChangePasswordAsync(CustomerChangePasswordRequest request, CancellationToken ct = default)
    {
        var response = await SendAsync(HttpMethod.Post, "api/account/change-password", JsonContent.Create(request, options: JsonOptions), ct);
        if (!response.IsSuccessStatusCode)
            throw new CustomerApiException(await ReadServerErrorMessageAsync(response, ct) ?? "No se pudo cambiar la contraseña.");
    }

    public Task<CustomerAuthResponse> LoginAsync(CustomerLoginRequest request, CancellationToken ct = default)
        => SendAndReadOkAsync<CustomerAuthResponse>(HttpMethod.Post, "api/account/login", JsonContent.Create(request, options: JsonOptions), "Email o contraseña incorrectos.", ct);

    // Register surfaces typed validation errors (duplicate email, weak password), so the
    // server's own message is preferred over the generic fallback.
    public Task<CustomerAuthResponse> RegisterAsync(CustomerRegisterRequest request, CancellationToken ct = default)
        => SendAndReadOkAsync<CustomerAuthResponse>(HttpMethod.Post, "api/account/register", JsonContent.Create(request, options: JsonOptions), "No se pudo crear la cuenta.", ct);

    public Task<PaginatedResponse<CustomerOrderDto>> GetOrdersAsync(int page, int pageSize = 10, CancellationToken ct = default)
        => SendAndReadOkAsync<PaginatedResponse<CustomerOrderDto>>(HttpMethod.Get, $"api/account/orders?page={page}&pageSize={pageSize}", content: null, "No se pudo cargar el historial de pedidos.", ct);

    // Detail 404s read as "not found" on the page (CustomerApiException.StatusCode),
    // so the fallback message only covers transport/unexpected failures.
    public Task<CustomerOrderDetailDto> GetOrderDetailAsync(Guid orderId, CancellationToken ct = default)
        => SendAndReadOkAsync<CustomerOrderDetailDto>(HttpMethod.Get, $"api/account/orders/{orderId}", content: null, "No se pudo cargar el pedido.", ct);

    public Task<PaymentPreferenceResponse> CreateOrderPaymentPreferenceAsync(Guid orderId, CancellationToken ct = default)
        => SendAndReadOkAsync<PaymentPreferenceResponse>(HttpMethod.Post, $"api/account/orders/{orderId}/payment-preference", content: null, "No se pudo iniciar el pago del pedido.", ct);

    public async Task<byte[]> ExportMyDataAsync(CancellationToken ct = default)
    {
        var response = await SendAsync(HttpMethod.Get, "api/account/me/export", content: null, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new CustomerApiException(
                await ReadServerErrorMessageAsync(response, ct) ?? "No se pudieron descargar tus datos.",
                (int)response.StatusCode);
        }

        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task DeleteMyAccountAsync(CustomerDeleteAccountRequest request, CancellationToken ct = default)
    {
        var response = await SendAsync(HttpMethod.Delete, "api/account/me", JsonContent.Create(request, options: JsonOptions), ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new CustomerApiException(
                await ReadServerErrorMessageAsync(response, ct) ?? "No se pudo eliminar la cuenta.",
                (int)response.StatusCode);
        }
    }

    private async Task<T> SendAndReadOkAsync<T>(HttpMethod method, string endpoint, HttpContent? content, string fallbackError, CancellationToken ct)
    {
        var response = await SendAsync(method, endpoint, content, ct);
        return await ReadOkAsync<T>(response, fallbackError, ct, endpoint);
    }
}
