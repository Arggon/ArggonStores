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
    /// Resolves an API-relative path (e.g. the MercadoPago OAuth start URL) to an absolute URL on
    /// the API origin, for top-level browser navigation. Test doubles return the path unchanged.
    /// </summary>
    string ResolveApiUrl(string path) => path;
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
