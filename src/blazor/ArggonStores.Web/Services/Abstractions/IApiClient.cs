namespace ArggonStores.Web.Services.Abstractions;






public interface IApiClient : IDisposable
{

    Task<T> GetAsync<T>(string url, CancellationToken ct = default);




    string ResolveApiUrl(string path) => path;

    Task<T> PostAsync<T>(string url, object body, CancellationToken ct = default);

    Task<T> PutAsync<T>(string url, object body, CancellationToken ct = default);

    Task DeleteAsync(string url, CancellationToken ct = default);

    Task<T> PublicGetAsync<T>(string url, CancellationToken ct = default);

    Task<T> PublicPostAsync<T>(string url, object body, CancellationToken ct = default);

    Task PublicDeleteAsync(string url, CancellationToken ct = default);

    Task<T> PublicGetWithHeadersAsync<T>(string url, Dictionary<string, string> headers, CancellationToken ct = default);

    Task<T> PublicPostWithHeadersAsync<T>(string url, object body, Dictionary<string, string> headers, CancellationToken ct = default);


    Task<byte[]> GetRawAsync(string url, CancellationToken ct = default);

    Task<byte[]> PostRawAsync(string url, object body, CancellationToken ct = default);
}
