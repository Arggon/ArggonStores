using ArggonStores.Application.Auth;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Legal;
using ArggonStores.Application.Stores;
using ArggonStores.Shared.Store;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.ValueObjects;
using ErrorOr;
using Microsoft.Extensions.Options;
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
    private readonly ITrialSubscriptionOnRegister _trialOnRegister;
    private readonly TimeProvider _timeProvider;
    private readonly IMerchantAgreementAcceptanceService _merchantAgreementAcceptance;
    private readonly ITenantContext _tenantContext;

    public StoreService(IStoreRepository storeRepository, IUserRepository userRepository, IStoreSettingsRepository storeSettingsRepository, IUnitOfWork unitOfWork, IPasswordHasher passwordHasher, IRefreshTokenRepository refreshTokenRepository, IStoreActivityChecker storeActivityChecker, ITrialSubscriptionOnRegister trialOnRegister, IMerchantAgreementAcceptanceService merchantAgreementAcceptance, ITenantContext tenantContext, TimeProvider? timeProvider = null)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _storeActivityChecker = storeActivityChecker;
        _merchantAgreementAcceptance = merchantAgreementAcceptance;
        _tenantContext = tenantContext;
        _storeRepository = storeRepository;
        _userRepository = userRepository;
        _storeSettingsRepository = storeSettingsRepository;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _trialOnRegister = trialOnRegister;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<StoreSummaryDto?> GetSummaryByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetByIdAsync(id, cancellationToken);
        if (store is null)
            return null;

        return new StoreSummaryDto
        {
            Id = store.Id,
            Name = store.Name,
            LogoUrl = store.LogoUrl,
            FooterMessage = store.FooterMessage,
            Address = store.Address,
            Subdomain = store.Subdomain,
            IsActive = store.IsActive
        };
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
        // Subdomains are stored lowercase (StoreSubdomain.Normalize on register/update).
        // Normalize the lookup key so staff + public GETs share uniform 404/200 for mixed
        // case (#926 / #1121 QA) — OutputCache must not be the only path that "works".
        if (string.IsNullOrWhiteSpace(subdomain))
            return null;

        var normalized = StoreSubdomain.Normalize(subdomain);
        var store = await _storeRepository.GetBySubdomainAsync(normalized, cancellationToken);

        if (store is null || !store.IsActive)
            return null;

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
    // Request with a descriptive validation message". deploy-prod.sh no longer
    // POSTs /api/stores/register; the Day C admin step verifies the existing
    // account with a login smoke test and never depends on public self-signup.
    public async Task<ErrorOr<RegisterStoreResponseDto>> RegisterAsync(CreateStoreDto request, string? clientIpAddress = null, string? clientUserAgent = null, CancellationToken cancellationToken = default)
    {
        // Release gate (task-release-merchant-agreement-draft-gate, plan O6 / G-7): self-signup
        // stays closed while MerchantAgreement:Published is off (the default), because the
        // Terms/DPA are still unreviewed drafts. The acceptance service is the single place that
        // decides the gate (IsPublished), so every acceptance path shares one source. Checked
        // first, before any lookup or write, so a closed signup never records an acceptance and
        // never reveals whether a subdomain or username exists.
        if (!_merchantAgreementAcceptance.IsPublished)
        {
            return Error.Validation(
                MerchantAgreementErrorCodes.SelfSignupClosed,
                "El alta de tiendas está cerrada por ahora: el Acuerdo con el Comercio y su Anexo A (DPA) todavía son borradores no vigentes.",
                new Dictionary<string, object> { [MerchantAgreementErrorCodes.DetailEnKey] = MerchantAgreementErrorCodes.SelfSignupClosedDetailEn });
        }

        if (!request.AcceptTerms || !request.AcceptDpa)
            return Error.Validation("MerchantAgreement.AcceptanceRequired", "You must accept the Merchant Agreement and the DPA to register a store.");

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
            _timeProvider.GetUtcNow().UtcDateTime);

        await _storeRepository.AddAsync(store, cancellationToken);

        // Anonymous Register has no middleware tenant. StoreSettings, MerchantAgreementAcceptance,
        // and StoreSubscription are ITenantScoped — RunAs once the store id is known.
        using (_tenantContext.RunAs(store.Id, "store-register"))
        {
            await _storeSettingsRepository.AddAsync(new StoreSettings(Guid.NewGuid(), store.Id), cancellationToken);

            var owner = CreateOwnerUser(request, store.Id);

            await _userRepository.AddAsync(owner, cancellationToken);

            await _merchantAgreementAcceptance.RecordSignupAcceptancesAsync(
                store.Id,
                owner.Id,
                UserRole.Manager,
                request.Locale,
                _timeProvider.GetUtcNow().UtcDateTime,
                clientIpAddress,
                clientUserAgent,
                cancellationToken);

            // #973 Slice 1: same registration transaction when Billing:SubscriptionsEnabled.
            await _trialOnRegister.EnsureTrialAsync(store.Id, _timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return new RegisterStoreResponseDto
            {
                StoreId = store.Id,
                UserId = owner.Id
            };
        }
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
    // Error by RegisterAsync.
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
            CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
        };
    }
}
