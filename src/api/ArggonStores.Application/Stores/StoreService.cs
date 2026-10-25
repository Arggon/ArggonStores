using ArggonStores.Application.Auth;
using ArggonStores.Application.Stores;
using ArggonStores.Shared.Store;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.ValueObjects;
using ErrorOr;
using System.Net.Mail;
using System.Text.RegularExpressions;

namespace ArggonStores.Application.Stores;

public class StoreService : IStoreService
{
    private static readonly Regex PhoneRegex = new(@"^[0-9+() -]{7,20}$", RegexOptions.CultureInvariant);

    private readonly IStoreRepository _storeRepository;
    private readonly IUserRepository _userRepository;
    private readonly IStoreSettingsRepository _storeSettingsRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;

    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IStoreActivityChecker _storeActivityChecker;

    public StoreService(IStoreRepository storeRepository, IUserRepository userRepository, IStoreSettingsRepository storeSettingsRepository, IUnitOfWork unitOfWork, IPasswordHasher passwordHasher, IRefreshTokenRepository refreshTokenRepository, IStoreActivityChecker storeActivityChecker)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _storeActivityChecker = storeActivityChecker;
        _storeRepository = storeRepository;
        _userRepository = userRepository;
        _storeSettingsRepository = storeSettingsRepository;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
    }

    public async Task<List<StoreSummaryDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var stores = await _storeRepository.GetAllAsync(cancellationToken);
        return stores
            .OrderBy(s => s.Name)
            .Select(s => new StoreSummaryDto
            {
                Id = s.Id,
                Name = s.Name,
                LogoUrl = s.LogoUrl,
                FooterMessage = s.FooterMessage,
                Address = s.Address,
                Subdomain = s.Subdomain,
                IsActive = s.IsActive
            })
            .ToList();
    }

    public async Task<List<StoreSummaryDto>> GetActiveStoresAsync(CancellationToken cancellationToken = default)
    {
        var stores = await _storeRepository.GetAllAsync(cancellationToken);
        return stores
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new StoreSummaryDto
            {
                Id = s.Id,
                Name = s.Name,
                LogoUrl = s.LogoUrl,
                FooterMessage = s.FooterMessage,
                Address = s.Address,
                Subdomain = s.Subdomain,
                IsActive = s.IsActive
            })
            .ToList();
    }

    public async Task<StoreDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetByIdAsync(id, cancellationToken);

        if (store is null)
            return null;

        return MapToDto(store);
    }

    public async Task<StoreDto?> GetBySubdomainAsync(string subdomain, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetBySubdomainAsync(subdomain, cancellationToken);

        if (store is null || !store.IsActive)
            return null;

        return MapToDto(store);
    }

    // Manager-only store creation carries typed result errors like RegisterAsync
    // (task-migrate-storescontroller-to-typed-result-errors): every known failure is
    // a coded Error whose description is curated business copy, so the controller
    // maps them through ErrorHttpMapper instead of catching and echoing exception
    // messages. Anything unexpected still throws and is contained by the global
    // exception handler's generic 500.
    public async Task<ErrorOr<StoreDto>> CreateAsync(CreateStoreDto request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Error.Validation("Store.Name", "Store name is required.");

        if (string.IsNullOrWhiteSpace(request.Address))
            return Error.Validation("Store.Address", "Store address is required.");

        if (string.IsNullOrWhiteSpace(request.Subdomain))
            return Error.Validation("Store.Subdomain", "Store subdomain is required.");

        request.Subdomain = StoreSubdomain.Normalize(request.Subdomain);
        if (StoreSubdomain.Validate(request.Subdomain) is { } createSubdomainError)
            return Error.Validation("Store.Subdomain", createSubdomainError);

        var existingStore = await _storeRepository.GetBySubdomainAsync(request.Subdomain, cancellationToken);
        if (existingStore is not null)
            return Error.Validation("Store.Subdomain", "A store with this subdomain already exists.");

        var shouldCreateOwner = !string.IsNullOrWhiteSpace(request.OwnerUsername)
            || !string.IsNullOrWhiteSpace(request.OwnerPassword);

        if (shouldCreateOwner)
        {
            if (ValidateOwnerCredentials(request) is { } ownerError)
                return ownerError;

            var existingUser = await _userRepository.GetByUsernameAsync(request.OwnerUsername!, cancellationToken);
            if (existingUser is not null)
                return Error.Validation("Store.OwnerUsername", "A user with this username already exists.");
        }

        var store = new Store(
            Guid.NewGuid(),
            request.Name,
            request.Address,
            request.Phone,
            request.Email,
            request.Hours,
            request.LogoUrl,
            request.Latitude,
            request.Longitude,
            request.Subdomain,
            DateTime.UtcNow);

        await _storeRepository.AddAsync(store, cancellationToken);

        await _storeSettingsRepository.AddAsync(new StoreSettings(Guid.NewGuid(), store.Id), cancellationToken);

        if (shouldCreateOwner)
        {
            await _userRepository.AddAsync(CreateOwnerUser(request, store.Id), cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapToDto(store);
    }

    // Anonymous self-serve store registration is hardened with typed Result errors
    // (task-api-endurecer-register-con-errores-tipados): every known failure is a
    // coded Error whose description is client-safe curated copy, so the controller
    // can map them through ErrorHttpMapper without ever surfacing an exception
    // message. Anything unexpected still throws and is contained by the global
    // exception handler's generic 500.
    // Duplicate subdomain/username deliberately stay Error.Validation (400), not
    // Error.Conflict (409): spec rate-limiting-087 pins duplicates to "400 Bad
    // Request with a descriptive validation message", and the CI deploy job treats
    // a 400 whose body contains "already exists" as idempotent success.
    public async Task<ErrorOr<RegisterStoreResponseDto>> RegisterAsync(CreateStoreDto request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Error.Validation("Store.Name", "Store name is required.");

        if (string.IsNullOrWhiteSpace(request.Address))
            return Error.Validation("Store.Address", "Store address is required.");

        if (string.IsNullOrWhiteSpace(request.Subdomain))
            return Error.Validation("Store.Subdomain", "Store subdomain is required.");

        request.Subdomain = StoreSubdomain.Normalize(request.Subdomain);
        if (StoreSubdomain.Validate(request.Subdomain) is { } registerSubdomainError)
            return Error.Validation("Store.Subdomain", registerSubdomainError);

        if (!string.IsNullOrWhiteSpace(request.Email) && !MailAddress.TryCreate(request.Email.Trim(), out _))
            return Error.Validation("Store.Email", "Store email is invalid.");

        if (!string.IsNullOrWhiteSpace(request.Phone) && !PhoneRegex.IsMatch(request.Phone.Trim()))
            return Error.Validation("Store.Phone", "Store phone is invalid.");

        if (ValidateOwnerCredentials(request) is { } ownerError)
            return ownerError;

        var existingStore = await _storeRepository.GetBySubdomainAsync(request.Subdomain, cancellationToken);
        if (existingStore is not null)
            return Error.Validation("Store.Subdomain", "A store with this subdomain already exists.");

        var existingUser = await _userRepository.GetByUsernameAsync(request.OwnerUsername!, cancellationToken);
        if (existingUser is not null)
            return Error.Validation("Store.OwnerUsername", "A user with this username already exists.");

        var store = new Store(
            Guid.NewGuid(),
            request.Name,
            request.Address,
            request.Phone,
            request.Email,
            request.Hours,
            request.LogoUrl,
            request.Latitude,
            request.Longitude,
            request.Subdomain,
            DateTime.UtcNow);

        await _storeRepository.AddAsync(store, cancellationToken);

        await _storeSettingsRepository.AddAsync(new StoreSettings(Guid.NewGuid(), store.Id), cancellationToken);

        var owner = CreateOwnerUser(request, store.Id);

        await _userRepository.AddAsync(owner, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new RegisterStoreResponseDto
        {
            StoreId = store.Id,
            UserId = owner.Id
        };
    }

    public async Task<ErrorOr<StoreDto>> UpdateAsync(Guid id, UpdateStoreDto request, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetByIdAsync(id, cancellationToken);
        if (store is null)
            return Error.NotFound("Store.NotFound", "Store not found.");

        if (!string.IsNullOrWhiteSpace(request.Subdomain))
        {
            // #766: only a new or changed subdomain must follow the rule; a store whose
            // existing subdomain predates it (grandfathered) can still be saved unchanged.
            var normalized = StoreSubdomain.Normalize(request.Subdomain);
            if (string.Equals(normalized, store.Subdomain, StringComparison.OrdinalIgnoreCase))
            {
                request.Subdomain = store.Subdomain;
            }
            else
            {
                if (StoreSubdomain.Validate(normalized) is { } updateSubdomainError)
                    return Error.Validation("Store.Subdomain", updateSubdomainError);
                request.Subdomain = normalized;
            }

            var existingStore = await _storeRepository.GetBySubdomainAsync(request.Subdomain, cancellationToken);
            if (existingStore is not null && existingStore.Id != id)
                return Error.Validation("Store.Subdomain", "A store with this subdomain already exists.");
        }

        // Mirrors Store.Update's footer guard so the known business failure stays a
        // coded 400 instead of falling through to the global handler's generic 500.
        if (request.FooterMessage is not null && request.FooterMessage.Length > 500)
            return Error.Validation("Store.FooterMessage", "Store footer message must be at most 500 characters long.");

        IvaCondition? ivaCondition = null;
        var clearIva = request.IvaCondition is not null && request.IvaCondition.Trim().Length == 0;
        if (request.IvaCondition is { Length: > 0 } ivaText)
        {
            if (!Enum.TryParse<IvaCondition>(ivaText, ignoreCase: false, out var parsedIva) || !Enum.IsDefined(parsedIva))
                return Error.Validation("Store.IvaCondition", "Unknown IVA condition.");
            ivaCondition = parsedIva;
        }

        if (request.Cuit is { } cuitText && cuitText.Trim().Length > 0 && !Cuit.IsValid(cuitText))
            return Error.Validation("Store.Cuit", "El CUIT debe tener 11 dígitos y un dígito verificador válido.");

        if (request.LegalName is { Length: > 200 })
            return Error.Validation("Store.LegalName", "La razón social debe tener como máximo 200 caracteres.");

        if (request.GrossIncomeNumber is { Length: > 50 })
            return Error.Validation("Store.GrossIncomeNumber", "El número de Ingresos Brutos debe tener como máximo 50 caracteres.");

        store.UpdateFiscalData(
            request.Cuit,
            request.LegalName,
            ivaCondition,
            request.GrossIncomeNumber,
            request.ActivityStartDate,
            clearIvaCondition: clearIva,
            clearActivityStartDate: request.ClearActivityStartDate);

        store.Update(
            request.Name,
            request.Address,
            request.Phone,
            request.Email,
            request.Hours,
            request.LogoUrl,
            request.Latitude,
            request.Longitude,
            request.Subdomain,
            request.FooterMessage);

        _storeRepository.Update(store);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapToDto(store);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetByIdAsync(id, cancellationToken);
        if (store is null)
            return false;

        store.Deactivate();

        _storeRepository.Update(store);
        // #928: sign the store's staff out everywhere in the same save, and drop the
        // cached "active" answer so their access tokens stop working right away.
        await _refreshTokenRepository.RevokeAllForStoreUsersAsync(id, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _storeActivityChecker.Invalidate(id);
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
        FooterMessage = store.FooterMessage,
        Latitude = store.Latitude,
        Longitude = store.Longitude,
        Subdomain = store.Subdomain,
        Cuit = store.Cuit,
        LegalName = store.LegalName,
        IvaCondition = store.IvaCondition?.ToString(),
        GrossIncomeNumber = store.GrossIncomeNumber,
        ActivityStartDate = store.ActivityStartDate,
        IsActive = store.IsActive,
        CreatedAt = store.CreatedAt,
        UpdatedAt = store.UpdatedAt
    };

    // Single home of the owner-credential validation copy, returned as a coded
    // Error by both CreateAsync and RegisterAsync.
    private static Error? ValidateOwnerCredentials(CreateStoreDto request)
    {
        if (string.IsNullOrWhiteSpace(request.OwnerUsername))
            return Error.Validation("Store.OwnerUsername", "Owner username is required.");

        if (string.IsNullOrWhiteSpace(request.OwnerPassword))
            return Error.Validation("Store.OwnerPassword", "Owner password is required.");

        return null;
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
