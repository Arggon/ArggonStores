namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for HTTP API communication with automatic Bearer token injection
/// and 401 → /login redirect on unauthorized responses.
/// Methods prefixed with <c>Public</c> skip auth token injection.
/// </summary>
public interface IApiClient : IDisposable
{
    /// <summary>Sends an authenticated GET request and deserializes the response.</summary>
    Task<T> GetAsync<T>(string url, CancellationToken ct = default);
    /// <summary>
    /// Sends an authenticated GET request with browser credentials included, so the API can
    /// set an HttpOnly cookie on its own origin (e.g. the MercadoPago OAuth nonce, Security #724).
    /// Test doubles fall back to <see cref="GetAsync{T}"/>.
    /// </summary>
    Task<T> GetWithBrowserCredentialsAsync<T>(string url, CancellationToken ct = default) => GetAsync<T>(url, ct);
    /// <summary>Sends an authenticated POST request with a JSON body and deserializes the response.</summary>
    Task<T> PostAsync<T>(string url, object body, CancellationToken ct = default);
    /// <summary>Sends an authenticated PUT request with a JSON body and deserializes the response.</summary>
    Task<T> PutAsync<T>(string url, object body, CancellationToken ct = default);
    /// <summary>Sends an authenticated DELETE request.</summary>
    Task DeleteAsync(string url, CancellationToken ct = default);
    /// <summary>Sends an unauthenticated GET request and deserializes the response.</summary>
    Task<T> PublicGetAsync<T>(string url, CancellationToken ct = default);
    /// <summary>Sends an unauthenticated POST request with a JSON body and deserializes the response.</summary>
    Task<T> PublicPostAsync<T>(string url, object body, CancellationToken ct = default);
    /// <summary>Sends an unauthenticated DELETE request.</summary>
    Task PublicDeleteAsync(string url, CancellationToken ct = default);
    /// <summary>Sends an unauthenticated GET request with custom headers and deserializes the response.</summary>
    Task<T> PublicGetWithHeadersAsync<T>(string url, Dictionary<string, string> headers, CancellationToken ct = default);
    /// <summary>Sends an unauthenticated POST request with a JSON body and custom headers, then deserializes the response.</summary>
    Task<T> PublicPostWithHeadersAsync<T>(string url, object body, Dictionary<string, string> headers, CancellationToken ct = default);

    /// <summary>Sends an authenticated GET request and returns raw bytes (for file downloads like PDFs).</summary>
    Task<byte[]> GetRawAsync(string url, CancellationToken ct = default);
    /// <summary>Sends an authenticated POST request with a JSON body and returns raw bytes.</summary>
    Task<byte[]> PostRawAsync(string url, object body, CancellationToken ct = default);
}
