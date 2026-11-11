using ArggonStores.Application.Common;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TimeZoneConverter;

namespace ArggonStores.Application.Stores;

public class StoreSettingsService : IStoreSettingsService
{
    private const string MaskPrefix = "••••";

    // MercadoPago marketplace OAuth refresh tokens are valid ~6 months and are
    // rotated on every refresh. When the last successful rotation is older than
    // this, the refresh token is presumed lapsed and the Manager must re-link
    // the seller account (the settings panel surfaces a "re-authorize" state).
    private static readonly TimeSpan OAuthRefreshTokenLifetime = TimeSpan.FromDays(180);

    private readonly IStoreSettingsRepository _storeSettingsRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDbExceptionInspector _dbExceptionInspector;
    private readonly IStoreCredentialProtector _credentialProtector;
    private readonly ILogger<StoreSettingsService> _logger;

    public StoreSettingsService(
        IStoreSettingsRepository storeSettingsRepository,
        IUnitOfWork unitOfWork,
        IDbExceptionInspector dbExceptionInspector,
        IStoreCredentialProtector credentialProtector,
        ILogger<StoreSettingsService> logger)
    {
        _storeSettingsRepository = storeSettingsRepository;
        _unitOfWork = unitOfWork;
        _dbExceptionInspector = dbExceptionInspector;
        _credentialProtector = credentialProtector;
        _logger = logger;
    }

    /// <summary>
    /// Read-only settings lookup (spec store-commerce-capabilities-140): returns
    /// <c>null</c> when the store has no settings row instead of creating one, so
    /// public paths (public store payload, storefront order validation) can read
    /// capability flags without the ensure-write side effect of
    /// <see cref="GetOrEnsureAsync"/>. A missing row means every capability flag
    /// is at its default (enabled).
    /// </summary>
    public async Task<StoreSettingsDto?> GetAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var settings = await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken);
        return settings is null ? null : ToDto(settings);
    }

    public async Task<ErrorOr<StoreSettingsDto>> GetOrEnsureAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var settings = await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken);
        if (settings != null)
            return ToDto(settings);

        var newSettings = new StoreSettings(Guid.NewGuid(), storeId);
        await _storeSettingsRepository.AddAsync(newSettings, cancellationToken);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
        {
            _logger.LogWarning(ex, "Unique violation while ensuring store settings for store {StoreId}", storeId);

            var existing = await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken);
            if (existing != null)
                return ToDto(existing);

            return Error.Conflict(description: "No se pudieron inicializar los settings de la tienda. Intentá nuevamente.");
        }
        catch (DbUpdateException ex) when (_dbExceptionInspector.IsForeignKeyViolation(ex))
        {
            _logger.LogWarning(ex, "Store {StoreId} does not exist while ensuring settings", storeId);
            return Error.NotFound();
        }

        return ToDto(newSettings);
    }

    public async Task<ErrorOr<StoreSettingsDto>> UpdateAsync(Guid storeId, UpdateStoreSettingsRequest request, CancellationToken cancellationToken = default)
    {
        var ensureResult = await GetOrEnsureAsync(storeId, cancellationToken);
        if (ensureResult.IsError)
            return ensureResult.FirstError;

        var settings = await _storeSettingsRepository.GetByStoreIdAsync(storeId, cancellationToken);
        if (settings == null)
            return Error.NotFound(description: "No se encontraron los settings de la tienda.");

        settings.UpdateRequireIndependentApprover(request.RequireIndependentApprover);

        var timezoneResult = ApplyTimezone(settings, request);
        if (timezoneResult.IsError)
            return timezoneResult.Errors;

        if (request.DeliveryEnabled is { } deliveryEnabled)
        {
            settings.UpdateDeliveryEnabled(deliveryEnabled);
        }

        var mercadoPagoResult = await ApplyMercadoPagoChangesAsync(settings, request, cancellationToken);
        if (mercadoPagoResult.IsError)
            return mercadoPagoResult.Errors;

        _storeSettingsRepository.Update(settings);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict(description: "Los settings fueron modificados por otra operación. Intentá nuevamente.");
        }

        return ToDto(settings);
    }

    // Returns Result.Updated on success; otherwise the validation Error.
    private ErrorOr<Updated> ApplyTimezone(StoreSettings settings, UpdateStoreSettingsRequest request)
    {
        var requestedTimezone = request.Timezone;

        // Null/empty clears the override (the store falls back to UTC downstream).
        if (string.IsNullOrWhiteSpace(requestedTimezone))
        {
            settings.UpdateTimezone(null);
            return Result.Updated;
        }

        // Normalize Windows-format identifiers ("Argentina Standard Time") to IANA
        // before lookup. On Linux, TZConvert.GetTimeZoneInfo(WindowsId) throws even
        // when TryWindowsToIana succeeds; ACA hosts are Linux.
        var lookupId = requestedTimezone;
        if (!requestedTimezone.Contains('/')
            && TZConvert.TryWindowsToIana(requestedTimezone, out var ianaId))
        {
            lookupId = ianaId;
        }

        TimeZoneInfo timeZone;
        try
        {
            timeZone = TZConvert.GetTimeZoneInfo(lookupId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            _logger.LogWarning(ex, "Rejected unknown timezone identifier {Timezone}", requestedTimezone);
            return Error.Validation(description: $"La zona horaria \"{requestedTimezone}\" no es válida.");
        }

        // Always persist IANA (timeZone.Id after an IANA lookup).
        settings.UpdateTimezone(timeZone.Id);
        return Result.Updated;
    }

    private async Task<ErrorOr<Updated>> ApplyMercadoPagoChangesAsync(StoreSettings settings, UpdateStoreSettingsRequest request, CancellationToken cancellationToken)
    {
        if (request.MercadoPagoEnabled is null
            && IsUnchanged(request.MercadoPagoAccessToken)
            && IsUnchanged(request.MercadoPagoPublicKey)
            && IsUnchanged(request.MercadoPagoWebhookSecret)
            && string.IsNullOrWhiteSpace(request.MercadoPagoMode)
            && string.IsNullOrWhiteSpace(request.MercadoPagoCollectorId)
            && string.IsNullOrWhiteSpace(request.MercadoPagoUserId))
        {
            return Result.Updated;
        }

        // Turning card payments ON (stored off/unset -> request true) requires a linked
        // account (OAuth or manual credentials), either already stored or supplied in this
        // same request; a masked placeholder means "keep the stored value". Stores that are
        // already on are not re-validated, so they can still save unrelated settings
        // (timezone, delivery, ...) even with legacy data missing credentials. Checked
        // before any mutation so a rejected request leaves the settings untouched.
        var turningOn = request.MercadoPagoEnabled == true && settings.MercadoPagoEnabled != true;
        if (turningOn)
        {
            var hasAccessToken = !IsUnchanged(request.MercadoPagoAccessToken)
                || !string.IsNullOrWhiteSpace(settings.MercadoPagoAccessTokenEncrypted);
            var hasPublicKey = !IsUnchanged(request.MercadoPagoPublicKey)
                || !string.IsNullOrWhiteSpace(settings.MercadoPagoPublicKey);
            if (!hasAccessToken || !hasPublicKey)
            {
                return Error.Validation(
                    code: StoreSettingsErrorCodes.MercadoPagoNotLinked,
                    description: StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage,
                    metadata: new Dictionary<string, object> { ["field"] = "mercadoPagoEnabled" });
            }
        }

        var accessTokenEncrypted = settings.MercadoPagoAccessTokenEncrypted;
        if (!IsUnchanged(request.MercadoPagoAccessToken))
        {
            accessTokenEncrypted = await _credentialProtector.EncryptAsync(request.MercadoPagoAccessToken!, cancellationToken);
        }

        var webhookSecretEncrypted = settings.MercadoPagoWebhookSecretEncrypted;
        if (!IsUnchanged(request.MercadoPagoWebhookSecret))
        {
            webhookSecretEncrypted = await _credentialProtector.EncryptAsync(request.MercadoPagoWebhookSecret!, cancellationToken);
        }

        var publicKey = settings.MercadoPagoPublicKey;
        if (!IsUnchanged(request.MercadoPagoPublicKey))
        {
            publicKey = request.MercadoPagoPublicKey;
        }

        settings.UpdateMercadoPagoCredentials(
            request.MercadoPagoEnabled ?? settings.MercadoPagoEnabled,
            accessTokenEncrypted,
            publicKey,
            webhookSecretEncrypted,
            string.IsNullOrWhiteSpace(request.MercadoPagoMode) ? settings.MercadoPagoMode : request.MercadoPagoMode,
            string.IsNullOrWhiteSpace(request.MercadoPagoCollectorId) ? settings.MercadoPagoCollectorId : request.MercadoPagoCollectorId,
            string.IsNullOrWhiteSpace(request.MercadoPagoUserId) ? settings.MercadoPagoUserId : request.MercadoPagoUserId,
            settings.MercadoPagoRefreshTokenEncrypted,
            settings.MercadoPagoAuthorizedAt);

        return Result.Updated;
    }

    private static StoreSettingsDto ToDto(StoreSettings settings)
    {
        var configured = !string.IsNullOrWhiteSpace(settings.MercadoPagoAccessTokenEncrypted)
            && !string.IsNullOrWhiteSpace(settings.MercadoPagoPublicKey);

        var oauthConfigured = !string.IsNullOrWhiteSpace(settings.MercadoPagoRefreshTokenEncrypted);
        var oauthNeedsReAuthorization = oauthConfigured
            && (!settings.MercadoPagoUpdatedAt.HasValue
                || DateTime.UtcNow - settings.MercadoPagoUpdatedAt.Value > OAuthRefreshTokenLifetime);

        return new StoreSettingsDto
        {
            StoreId = settings.StoreId,
            RequireIndependentApprover = settings.RequireIndependentApprover,
            Timezone = settings.Timezone,
            CreatedAt = settings.CreatedAt,
            UpdatedAt = settings.UpdatedAt,
            DeliveryEnabled = settings.DeliveryEnabled,
            MercadoPagoEnabled = settings.MercadoPagoEnabled,
            MercadoPagoConfigured = configured,
            MercadoPagoMode = settings.MercadoPagoMode,
            MercadoPagoPublicKeyMasked = Mask(settings.MercadoPagoPublicKey),
            MercadoPagoOAuthConfigured = oauthConfigured,
            MercadoPagoOAuthNeedsReAuthorization = oauthNeedsReAuthorization,
            MercadoPagoUpdatedAt = settings.MercadoPagoUpdatedAt,
            MercadoPagoAuthorizedAt = settings.MercadoPagoAuthorizedAt
        };
    }

    private static string Mask(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value.Length <= 4
            ? MaskPrefix
            : string.Concat(MaskPrefix, value.AsSpan(value.Length - 4));
    }

    private static bool IsUnchanged(string? value)
    {
        return string.IsNullOrWhiteSpace(value) || value.StartsWith(MaskPrefix, StringComparison.Ordinal);
    }
}
