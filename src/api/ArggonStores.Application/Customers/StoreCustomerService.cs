using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Customers;

namespace ArggonStores.Application.Customers;

/// <summary>Expected, user-facing failure of a Clientes operation (validation or duplicate email).</summary>
public sealed class StoreCustomerOperationException : DomainValidationException
{
    public StoreCustomerOperationException(string message, bool conflict = false) : base(message) => IsConflict = conflict;
    public bool IsConflict { get; }
}

public interface IStoreCustomerService
{
    Task<List<StoreCustomerDto>> ListAsync(Guid storeId, string? search, CancellationToken ct = default);
    Task<StoreCustomerDto?> GetAsync(Guid storeId, Guid id, CancellationToken ct = default);
    Task<StoreCustomerDto> CreateAsync(Guid storeId, SaveStoreCustomerRequest request, CancellationToken ct = default);
    Task<StoreCustomerDto?> UpdateAsync(Guid storeId, Guid id, SaveStoreCustomerRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid storeId, Guid id, CancellationToken ct = default);
    /// <summary>Fast POS lookup by name, DNI/CUIT, phone or email (min 2 chars, few results).</summary>
    Task<List<StoreCustomerLookupDto>> LookupAsync(Guid storeId, string? query, CancellationToken ct = default);
    /// <summary>Counter sales and paid online orders, newest first; null when the customer is not in the store.</summary>
    Task<List<StoreCustomerHistoryItem>?> GetHistoryAsync(Guid storeId, Guid id, CancellationToken ct = default);
}

public class StoreCustomerService : IStoreCustomerService
{
    private readonly IStoreCustomerRepository _repository;
    private readonly IUnitOfWork _unitOfWork;

    public StoreCustomerService(IStoreCustomerRepository repository, IUnitOfWork unitOfWork)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<StoreCustomerDto>> ListAsync(Guid storeId, string? search, CancellationToken ct = default)
    {
        var customers = await _repository.GetByStoreAsync(storeId, search, ct);
        var emails = customers.Where(c => c.Email != null).Select(c => c.Email!).Distinct().ToList();
        var stats = await _repository.GetOrderStatsAsync(storeId, emails, ct);
        var sales = await _repository.GetSaleStatsAsync(storeId, customers.Select(c => c.Id).ToList(), ct);
        return customers.Select(c => ToDto(
            c,
            c.Email != null && stats.TryGetValue(c.Email, out var s) ? s : null,
            sales.TryGetValue(c.Id, out var ss) ? ss : null)).ToList();
    }

    public async Task<StoreCustomerDto?> GetAsync(Guid storeId, Guid id, CancellationToken ct = default)
    {
        var c = await _repository.GetForStoreAsync(storeId, id, ct);
        if (c is null) return null;
        StoreCustomerOrderStats? s = null;
        if (c.Email != null)
            (await _repository.GetOrderStatsAsync(storeId, [c.Email], ct)).TryGetValue(c.Email, out s);
        (await _repository.GetSaleStatsAsync(storeId, [c.Id], ct)).TryGetValue(c.Id, out var ss);
        return ToDto(c, s, ss);
    }

    public async Task<List<StoreCustomerLookupDto>> LookupAsync(Guid storeId, string? query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
            return [];
        var found = await _repository.GetByStoreAsync(storeId, query, ct);
        return found.Take(LookupLimit)
            .Select(c => new StoreCustomerLookupDto { Id = c.Id, FullName = c.FullName, DocumentNumber = c.DocumentNumber, Phone = c.Phone })
            .ToList();
    }

    public async Task<List<StoreCustomerHistoryItem>?> GetHistoryAsync(Guid storeId, Guid id, CancellationToken ct = default)
    {
        var c = await _repository.GetForStoreAsync(storeId, id, ct);
        if (c is null) return null;
        var rows = await _repository.GetHistoryAsync(storeId, id, c.Email, HistoryLimit, ct);
        return rows.Select(r => new StoreCustomerHistoryItem
        {
            CreatedAt = DateTime.SpecifyKind(r.CreatedAtUtc, DateTimeKind.Utc),
            Channel = r.IsCounterSale ? "Mostrador" : "Online",
            Reference = r.Reference,
            Total = r.Total,
            Status = r.Status,
        }).ToList();
    }

    public async Task<StoreCustomerDto> CreateAsync(Guid storeId, SaveStoreCustomerRequest request, CancellationToken ct = default)
    {
        StoreCustomer customer;
        try
        {
            customer = new StoreCustomer(Guid.NewGuid(), storeId, request.FullName, request.DocumentNumber, request.Email, request.Phone, request.Notes);
        }
        catch (DomainValidationException ex) when (ex is not StoreCustomerOperationException)
        {
            throw new StoreCustomerOperationException(ex.Message);
        }
        await EnsureEmailFreeAsync(storeId, customer.Email, null, ct);
        await _repository.AddAsync(customer, ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return (await GetAsync(storeId, customer.Id, ct))!;
    }

    public async Task<StoreCustomerDto?> UpdateAsync(Guid storeId, Guid id, SaveStoreCustomerRequest request, CancellationToken ct = default)
    {
        var customer = await _repository.GetForStoreAsync(storeId, id, ct);
        if (customer is null) return null;
        try
        {
            customer.Update(request.FullName, request.DocumentNumber, request.Email, request.Phone, request.Notes);
        }
        catch (DomainValidationException ex) when (ex is not StoreCustomerOperationException)
        {
            throw new StoreCustomerOperationException(ex.Message);
        }
        await EnsureEmailFreeAsync(storeId, customer.Email, id, ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(storeId, id, ct);
    }

    public async Task<bool> DeleteAsync(Guid storeId, Guid id, CancellationToken ct = default)
    {
        var customer = await _repository.GetForStoreAsync(storeId, id, ct);
        if (customer is null) return false;
        _repository.Remove(customer);
        await _unitOfWork.SaveChangesAsync(ct);
        return true;
    }

    private async Task EnsureEmailFreeAsync(Guid storeId, string? email, Guid? exceptId, CancellationToken ct)
    {
        if (email != null && await _repository.EmailExistsAsync(storeId, email, exceptId, ct))
            throw new StoreCustomerOperationException("Ya tenés un cliente con ese email.", conflict: true);
    }

    public const int LookupLimit = 8;
    public const int HistoryLimit = 50;

    private static StoreCustomerDto ToDto(StoreCustomer c, StoreCustomerOrderStats? s, StoreCustomerSaleStats? ss) => new()
    {
        Id = c.Id,
        FullName = c.FullName,
        DocumentNumber = c.DocumentNumber,
        Email = c.Email,
        Phone = c.Phone,
        Notes = c.Notes,
        CreatedAt = c.CreatedAt,
        OrderCount = s?.OrderCount ?? 0,
        CounterSaleCount = ss?.SaleCount ?? 0,
        TotalSpent = (s?.TotalSpent ?? 0m) + (ss?.TotalSpent ?? 0m),
        LastOrderAt = Max(s?.LastOrderAt, ss?.LastSaleAt),
    };

    private static DateTime? Max(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : (a > b ? a : b);
}
