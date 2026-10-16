using ArggonStores.Shared.Customers;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public interface IStoreCustomerService
{
    Task<List<StoreCustomerDto>> ListAsync(string? search, CancellationToken ct = default);
    Task<StoreCustomerDto> CreateAsync(SaveStoreCustomerRequest request, CancellationToken ct = default);
    Task<StoreCustomerDto> UpdateAsync(Guid id, SaveStoreCustomerRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task<List<StoreCustomerLookupDto>> LookupAsync(string query, CancellationToken ct = default);
    Task<List<StoreCustomerHistoryItem>> GetHistoryAsync(Guid id, CancellationToken ct = default);
}

public class StoreCustomerService : IStoreCustomerService
{
    private readonly IApiClient _api;

    public StoreCustomerService(IApiClient api) => _api = api;

    public Task<List<StoreCustomerDto>> ListAsync(string? search, CancellationToken ct = default)
        => _api.GetAsync<List<StoreCustomerDto>>(
            string.IsNullOrWhiteSpace(search) ? "/api/customers" : $"/api/customers?search={Uri.EscapeDataString(search.Trim())}", ct);

    public Task<StoreCustomerDto> CreateAsync(SaveStoreCustomerRequest request, CancellationToken ct = default)
        => _api.PostAsync<StoreCustomerDto>("/api/customers", request, ct);

    public Task<StoreCustomerDto> UpdateAsync(Guid id, SaveStoreCustomerRequest request, CancellationToken ct = default)
        => _api.PutAsync<StoreCustomerDto>($"/api/customers/{id}", request, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default)
        => _api.DeleteAsync($"/api/customers/{id}", ct);

    public Task<List<StoreCustomerLookupDto>> LookupAsync(string query, CancellationToken ct = default)
        => _api.GetAsync<List<StoreCustomerLookupDto>>($"/api/customers/lookup?q={Uri.EscapeDataString(query.Trim())}", ct);

    public Task<List<StoreCustomerHistoryItem>> GetHistoryAsync(Guid id, CancellationToken ct = default)
        => _api.GetAsync<List<StoreCustomerHistoryItem>>($"/api/customers/{id}/history", ct);
}
