using ArggonStores.Application.Auth;
using ArggonStores.Application.Stores;
using ArggonStores.Shared.Store;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Stores;

public class StoreService : IStoreService
{
    private readonly IStoreRepository _storeRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;

    public StoreService(IStoreRepository storeRepository, IUserRepository userRepository, IUnitOfWork unitOfWork, IPasswordHasher passwordHasher)
    {
        _storeRepository = storeRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
    }

    public async Task<List<StoreSummaryDto>> GetAllAsync()
    {
        var stores = await _storeRepository.GetAllAsync();
        return stores
            .OrderBy(s => s.Name)
            .Select(s => new StoreSummaryDto
            {
                Id = s.Id,
                Name = s.Name,
                LogoUrl = s.LogoUrl,
                Address = s.Address,
                Subdomain = s.Subdomain,
                IsActive = s.IsActive
            })
            .ToList();
    }

    public async Task<List<StoreSummaryDto>> GetActiveStoresAsync()
    {
        var stores = await _storeRepository.GetAllAsync();
        return stores
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new StoreSummaryDto
            {
                Id = s.Id,
                Name = s.Name,
                LogoUrl = s.LogoUrl,
                Address = s.Address,
                Subdomain = s.Subdomain,
                IsActive = s.IsActive
            })
            .ToList();
    }

    public async Task<StoreDto?> GetByIdAsync(Guid id)
    {
        var store = await _storeRepository.GetByIdAsync(id);

        if (store is null)
            return null;

        return MapToDto(store);
    }

    public async Task<StoreDto?> GetBySubdomainAsync(string subdomain)
    {
        var store = await _storeRepository.GetBySubdomainAsync(subdomain);

        if (store is null || !store.IsActive)
            return null;

        return MapToDto(store);
    }

    public async Task<StoreDto> CreateAsync(CreateStoreDto request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Store name is required.");

        if (string.IsNullOrWhiteSpace(request.Address))
            throw new InvalidOperationException("Store address is required.");

        if (string.IsNullOrWhiteSpace(request.Subdomain))
            throw new InvalidOperationException("Store subdomain is required.");

        var existingStore = await _storeRepository.GetBySubdomainAsync(request.Subdomain);
        if (existingStore is not null)
            throw new InvalidOperationException("A store with this subdomain already exists.");

        var shouldCreateOwner = !string.IsNullOrWhiteSpace(request.OwnerUsername)
            || !string.IsNullOrWhiteSpace(request.OwnerPassword);

        if (shouldCreateOwner)
        {
            ValidateOwnerCredentials(request);

            var existingUser = await _userRepository.GetByUsernameAsync(request.OwnerUsername!);
            if (existingUser is not null)
                throw new InvalidOperationException("A user with this username already exists.");
        }

        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = request.Name,
            Address = request.Address,
            Phone = request.Phone,
            Email = request.Email,
            Hours = request.Hours,
            LogoUrl = request.LogoUrl,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Subdomain = request.Subdomain,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await _storeRepository.AddAsync(store);

        if (shouldCreateOwner)
        {
            await _userRepository.AddAsync(CreateOwnerUser(request, store.Id));
        }

        await _unitOfWork.SaveChangesAsync();

        return MapToDto(store);
    }

    public async Task<RegisterStoreResponseDto> RegisterAsync(CreateStoreDto request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Store name is required.");

        if (string.IsNullOrWhiteSpace(request.Address))
            throw new InvalidOperationException("Store address is required.");

        if (string.IsNullOrWhiteSpace(request.Subdomain))
            throw new InvalidOperationException("Store subdomain is required.");

        ValidateOwnerCredentials(request);

        var existingStore = await _storeRepository.GetBySubdomainAsync(request.Subdomain);
        if (existingStore is not null)
            throw new InvalidOperationException("A store with this subdomain already exists.");

        var existingUser = await _userRepository.GetByUsernameAsync(request.OwnerUsername!);
        if (existingUser is not null)
            throw new InvalidOperationException("A user with this username already exists.");

        var store = new Store
        {
            Id = Guid.NewGuid(),
            Name = request.Name,
            Address = request.Address,
            Phone = request.Phone,
            Email = request.Email,
            Hours = request.Hours,
            LogoUrl = request.LogoUrl,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Subdomain = request.Subdomain,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await _storeRepository.AddAsync(store);

        var owner = CreateOwnerUser(request, store.Id);

        await _userRepository.AddAsync(owner);
        await _unitOfWork.SaveChangesAsync();

        return new RegisterStoreResponseDto
        {
            StoreId = store.Id,
            UserId = owner.Id
        };
    }

    public async Task<StoreDto?> UpdateAsync(Guid id, UpdateStoreDto request)
    {
        var store = await _storeRepository.GetByIdAsync(id);
        if (store is null)
            return null;

        if (!string.IsNullOrWhiteSpace(request.Name))
            store.Name = request.Name;

        if (!string.IsNullOrWhiteSpace(request.Address))
            store.Address = request.Address;

        if (request.Phone is not null)
            store.Phone = request.Phone;

        if (request.Email is not null)
            store.Email = request.Email;

        if (request.Hours is not null)
            store.Hours = request.Hours;

        if (request.LogoUrl is not null)
            store.LogoUrl = request.LogoUrl;

        if (request.Latitude.HasValue)
            store.Latitude = request.Latitude;

        if (request.Longitude.HasValue)
            store.Longitude = request.Longitude;

        if (!string.IsNullOrWhiteSpace(request.Subdomain))
        {
            var existingStore = await _storeRepository.GetBySubdomainAsync(request.Subdomain);
            if (existingStore is not null && existingStore.Id != id)
                throw new InvalidOperationException("A store with this subdomain already exists.");

            store.Subdomain = request.Subdomain;
        }

        store.UpdatedAt = DateTime.UtcNow;

        _storeRepository.Update(store);
        await _unitOfWork.SaveChangesAsync();

        return MapToDto(store);
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var store = await _storeRepository.GetByIdAsync(id);
        if (store is null)
            return false;

        store.IsActive = false;
        store.UpdatedAt = DateTime.UtcNow;

        _storeRepository.Update(store);
        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    private static StoreDto MapToDto(Store store) => new()
    {
        Id = store.Id,
        Name = store.Name,
        Address = store.Address,
        Phone = store.Phone,
        Email = store.Email,
        Hours = store.Hours,
        LogoUrl = store.LogoUrl,
        Latitude = store.Latitude,
        Longitude = store.Longitude,
        Subdomain = store.Subdomain,
        IsActive = store.IsActive,
        CreatedAt = store.CreatedAt,
        UpdatedAt = store.UpdatedAt
    };

    private static void ValidateOwnerCredentials(CreateStoreDto request)
    {
        if (string.IsNullOrWhiteSpace(request.OwnerUsername))
            throw new InvalidOperationException("Owner username is required.");

        if (string.IsNullOrWhiteSpace(request.OwnerPassword))
            throw new InvalidOperationException("Owner password is required.");
    }

    private User CreateOwnerUser(CreateStoreDto request, Guid storeId)
    {
        return new User
        {
            Id = Guid.NewGuid(),
            Username = request.OwnerUsername!,
            PasswordHash = _passwordHasher.Hash(request.OwnerPassword!),
            FullName = request.OwnerUsername!,
            Role = UserRole.Manager,
            StoreId = storeId,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
    }
}
