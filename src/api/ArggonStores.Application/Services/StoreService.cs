using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class StoreService
{
    private readonly PosDbContext _context;

    public StoreService(PosDbContext context)
    {
        _context = context;
    }

    public async Task<List<StoreSummaryDto>> GetAllAsync()
    {
        return await _context.Stores
            .AsNoTracking()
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
            .ToListAsync();
    }

    public async Task<List<StoreSummaryDto>> GetActiveStoresAsync()
    {
        return await _context.Stores
            .AsNoTracking()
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
            .ToListAsync();
    }

    public async Task<StoreDto?> GetByIdAsync(Guid id)
    {
        var store = await _context.Stores
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == id);

        if (store is null)
            return null;

        return MapToDto(store);
    }

    public async Task<StoreDto?> GetBySubdomainAsync(string subdomain)
    {
        var store = await _context.Stores
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.Subdomain == subdomain && s.IsActive);

        if (store is null)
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

        var subdomainExists = await _context.Stores.AnyAsync(s => s.Subdomain == request.Subdomain);
        if (subdomainExists)
            throw new InvalidOperationException("A store with this subdomain already exists.");

        var shouldCreateOwner = !string.IsNullOrWhiteSpace(request.OwnerUsername)
            || !string.IsNullOrWhiteSpace(request.OwnerPassword);

        if (shouldCreateOwner)
        {
            ValidateOwnerCredentials(request);

            var usernameExists = await _context.Users.AnyAsync(u => u.Username == request.OwnerUsername);
            if (usernameExists)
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

        _context.Stores.Add(store);

        if (shouldCreateOwner)
        {
            _context.Users.Add(CreateOwnerUser(request, store.Id));
        }

        await _context.SaveChangesAsync();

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

        var subdomainExists = await _context.Stores.AnyAsync(s => s.Subdomain == request.Subdomain);
        if (subdomainExists)
            throw new InvalidOperationException("A store with this subdomain already exists.");

        var usernameExists = await _context.Users.AnyAsync(u => u.Username == request.OwnerUsername);
        if (usernameExists)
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

        _context.Stores.Add(store);

        var owner = CreateOwnerUser(request, store.Id);

        _context.Users.Add(owner);
        await _context.SaveChangesAsync();

        return new RegisterStoreResponseDto
        {
            StoreId = store.Id,
            UserId = owner.Id
        };
    }

    public async Task<StoreDto?> UpdateAsync(Guid id, UpdateStoreDto request)
    {
        var store = await _context.Stores.FindAsync(id);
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
            var subdomainExists = await _context.Stores
                .AnyAsync(s => s.Subdomain == request.Subdomain && s.Id != id);
            if (subdomainExists)
                throw new InvalidOperationException("A store with this subdomain already exists.");

            store.Subdomain = request.Subdomain;
        }

        store.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return MapToDto(store);
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var store = await _context.Stores.FindAsync(id);
        if (store is null)
            return false;

        store.IsActive = false;
        store.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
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

    private static User CreateOwnerUser(CreateStoreDto request, Guid storeId)
    {
        return new User
        {
            Id = Guid.NewGuid(),
            Username = request.OwnerUsername!,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.OwnerPassword!),
            FullName = request.OwnerUsername!,
            Role = UserRole.Manager,
            StoreId = storeId,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
    }
}
