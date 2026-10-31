using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Application.Common;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Store;
using ErrorOr;
using MercadoPago.Client;
using MercadoPago.Client.OAuth;
using MercadoPago.Error;
using MercadoPago.Resource.OAuth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.MercadoPago;

/// <summary>
/// Marketplace OAuth onboarding and token rotation for per-store MercadoPago
/// credentials (design D2). Uses the platform-wide
/// <see cref="MercadoPagoApplicationSettings"/> app credentials to build seller
/// authorization URLs, exchange authorization codes, and refresh tokens.
/// Persisted secrets (AccessToken / RefreshToken) are encrypted via
/// <see cref="IStoreCredentialProtector"/> and never leave the service boundary.
/// </summary>
public sealed class MercadoPagoOAuthService : IMercadoPagoOAuthService
{
    private const string ProdMode = "prod";
    private const string SandboxMode = "sandbox";
    private const string InvalidGrant = "invalid_grant";
    private const string OAuthTokenUrl = "https://api.mercadopago.com/oauth/token";

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IOptions<MercadoPagoApplicationSettings> _appSettings;
    private readonly IStoreCredentialProtector _protector;
    private readonly PosDbContext _dbContext;
    private readonly OAuthClient _oauthClient;
    private readonly HttpClient? _httpClient;
    private readonly ITenantContext _tenantContext;
    private readonly IDbExceptionInspector _dbExceptionInspector;
    private readonly ILogger<MercadoPagoOAuthService> _logger;

    /// <summary>#1049 / #1054: same copy for the app-level cross-store refusal and the 23505 race loser.</summary>
    private const string CrossStoreMpAccountConflictDescription =
        "Esta cuenta de Mercado Pago ya está vinculada a otra tienda. Desvinculala allá o usá otra cuenta de Mercado Pago.";

    public MercadoPagoOAuthService(
        IOptions<MercadoPagoApplicationSettings> appSettings,
        IStoreCredentialProtector protector,
        PosDbContext dbContext,
        OAuthClient oauthClient,
        ITenantContext tenantContext,
        IDbExceptionInspector dbExceptionInspector,
        ILogger<MercadoPagoOAuthService> logger,
        HttpClient? httpClient = null)
    {
        _appSettings = appSettings;
        _protector = protector;
        _dbContext = dbContext;
        _oauthClient = oauthClient;
        _tenantContext = tenantContext;
        _dbExceptionInspector = dbExceptionInspector;
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<ErrorOr<MercadoPagoOAuthAuthorizationUrlDto>> GetAuthorizationUrlAsync(
        Guid storeId,
        string state,
        CancellationToken cancellationToken = default)
    {
        var app = _appSettings.Value;
        if (string.IsNullOrWhiteSpace(app.ClientId))
        {
            return Error.Failure(description: "MercadoPagoApplication:ClientId no está configurado.");
        }

        // MercadoPago requires the redirect_uri to be a static URL that matches
        // exactly the Redirect URL registered for the app. Any per-store value is
        // carried back through the OAuth `state` parameter, never embedded in the
        // redirect_uri (the docs reject URLs that do not match the configuration).
        var redirectUri = app.RedirectUri;
        if (string.IsNullOrWhiteSpace(redirectUri))
        {
            return Error.Failure(description: "MercadoPagoApplication:RedirectUri no está configurado.");
        }

        // The SDK resolves the seller country via GET /users/me using the
        // platform account access token; pass it explicitly so we never rely on
        // the global static MercadoPagoConfig.AccessToken.
        var requestOptions = string.IsNullOrWhiteSpace(app.AccessToken)
            ? new RequestOptions()
            : new RequestOptions { AccessToken = app.AccessToken };

        string? authorizationUrl;
        try
        {
            authorizationUrl = await _oauthClient.GetAuthorizationURLAsync(
                app.ClientId, redirectUri, requestOptions, cancellationToken);
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogError(ex,
                "Failed to build MercadoPago authorization URL for store {StoreId}. StatusCode: {StatusCode}",
                storeId, ex.StatusCode);
            return Error.Failure(description: "No se pudo generar la URL de autorización de Mercado Pago.");
        }

        if (string.IsNullOrWhiteSpace(authorizationUrl))
        {
            _logger.LogWarning(
                "MercadoPago returned no authorization URL for store {StoreId} (platform access token missing or invalid).",
                storeId);
            return Error.Failure(description: "No se pudo generar la URL de autorización de Mercado Pago.");
        }

        // The SDK's GetAuthorizationURLAsync does not support a `state` parameter.
        // Append the opaque, single-use state issued by IMercadoPagoOAuthStateStore
        // (Security #724); MercadoPago echoes it back on the callback, where it is
        // consumed to recover the store. Never put the raw storeId here.
        authorizationUrl = AppendState(authorizationUrl, state);

        return new MercadoPagoOAuthAuthorizationUrlDto { AuthorizationUrl = authorizationUrl };
    }

    public async Task<ErrorOr<Success>> HandleAuthorizationCallbackAsync(
        Guid storeId,
        string authorizationCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authorizationCode))
        {
            return Error.Validation(description: "Falta el código de autorización de Mercado Pago.");
        }

        var app = _appSettings.Value;
        if (string.IsNullOrWhiteSpace(app.ClientId) || string.IsNullOrWhiteSpace(app.ClientSecret))
        {
            return Error.Failure(description: "Las credenciales de la aplicación de Mercado Pago no están configuradas.");
        }

        // Static redirect_uri matching the app's registered Redirect URL (see
        // GetAuthorizationUrlAsync); the storeId comes from the `state` parameter.
        var redirectUri = app.RedirectUri;
        if (string.IsNullOrWhiteSpace(redirectUri))
        {
            return Error.Failure(description: "MercadoPagoApplication:RedirectUri no está configurado.");
        }

        OAuthTokenResult credential;
        try
        {
            credential = await ExchangeAsync(app, authorizationCode, redirectUri, cancellationToken);
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogError(ex,
                "MercadoPago OAuth code exchange failed for store {StoreId}. StatusCode: {StatusCode}, Error: {Error}",
                storeId, ex.StatusCode, ex.ApiError?.Error);
            return Error.Failure(description: "El intercambio del código de autorización falló. Volvé a vincular la cuenta.");
        }
        catch (OAuthTokenAcquisitionException ex)
        {
            _logger.LogError(ex.InnerException ?? ex,
                "MercadoPago OAuth code exchange failed for store {StoreId}. StatusCode: {StatusCode}, Error: {Error}",
                storeId, ex.StatusCode, ex.ErrorCode);
            return Error.Failure(description: "El intercambio del código de autorización falló. Volvé a vincular la cuenta.");
        }

        if (credential is null || string.IsNullOrWhiteSpace(credential.AccessToken))
        {
            _logger.LogWarning("MercadoPago OAuth exchange returned no credential for store {StoreId}.", storeId);
            return Error.Failure(description: "Mercado Pago no devolvió credenciales válidas.");
        }

        var accessTokenEncrypted = await _protector.EncryptAsync(credential.AccessToken, cancellationToken);
        var refreshTokenEncrypted = string.IsNullOrWhiteSpace(credential.RefreshToken)
            ? null
            : await _protector.EncryptAsync(credential.RefreshToken, cancellationToken);

        var userId = credential.UserId == 0 ? string.Empty : credential.UserId.ToString();
        var mode = credential.LiveMode ? ProdMode : SandboxMode;

        // Security #752: refuse linking an MP user_id that already belongs to another store.
        // Same-store re-link (token refresh / re-authorize) is allowed. Log ids only - never tokens.
        // S2 (#1038 / #1049): StoreSettings is ITenantScoped; under the target store's
        // RunAs (or an unset tenant) the other store's row is invisible / throws. Narrow
        // platform select of StoreId only — never full settings.
        if (!string.IsNullOrEmpty(userId))
        {
            Guid? conflictingStoreId;
            using (_tenantContext.RunAsPlatform("mercadopago-link-cross-store-check"))
            {
                conflictingStoreId = await _dbContext.StoreSettings
                    .AsNoTracking()
                    .Where(s => s.StoreId != storeId
                        && (s.MercadoPagoUserId == userId || s.MercadoPagoCollectorId == userId))
                    .Select(s => (Guid?)s.StoreId)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            if (conflictingStoreId is not null)
            {
                _logger.LogWarning(
                    "Refused MercadoPago OAuth link: MP user {MercadoPagoUserId} already linked to store {ExistingStoreId}; requested store {StoreId}.",
                    userId, conflictingStoreId, storeId);
                return Error.Conflict(description: CrossStoreMpAccountConflictDescription);
            }
        }

        // Resolve the seller's email/nickname (GET /users/me) so the gateway can send a valid
        // test/real payer when the request does not carry a PayerEmail. In sandbox the
        // seller email is a @testuser.com address (a valid test payer); in prod it is the
        // seller's real email. Failure is non-blocking — the email is only a payer fallback.
        // Nickname is audit-only (#752); never log access/refresh tokens.
        var sellerProfile = await GetSellerProfileAsync(credential.AccessToken, cancellationToken);
        var sellerEmail = sellerProfile.Email;

        // Anonymous OAuth callback has no middleware tenant; StoreSettings is ITenantScoped.
        // storeId comes from the consumed state — never RunAsPlatform for this persist.
        using (_tenantContext.RunAs(storeId, "mercadopago-oauth-callback"))
        {
            var settings = await _dbContext.StoreSettings
                .FirstOrDefaultAsync(s => s.StoreId == storeId, cancellationToken);
            if (settings is null)
            {
                settings = new StoreSettings(Guid.NewGuid(), storeId);
                _dbContext.StoreSettings.Add(settings);
            }

            settings.UpdateMercadoPagoCredentials(
                enabled: true,
                accessTokenEncrypted,
                publicKey: credential.PublicKey,
                webhookSecretEncrypted: settings.MercadoPagoWebhookSecretEncrypted,
                mode: mode,
                collectorId: userId,
                userId: userId,
                refreshTokenEncrypted: refreshTokenEncrypted,
                authorizedAt: DateTime.UtcNow,
                sellerEmail: sellerEmail);

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolationOn(
                ex, StoreSettings.MercadoPagoUserIdUniqueIndexName))
            {
                // #1054: race loser lost to UX_StoreSettings_MercadoPagoUserId after both
                // stores passed the #1049 app check. Same Conflict copy as the app refusal.
                _logger.LogWarning(
                    ex,
                    "Refused MercadoPago OAuth link (unique index): MP user {MercadoPagoUserId} race for store {StoreId}.",
                    userId,
                    storeId);
                return Error.Conflict(description: CrossStoreMpAccountConflictDescription);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Failed to persist MercadoPago OAuth credentials for store {StoreId}.", storeId);
                return Error.Failure(description: "No se pudieron guardar las credenciales de Mercado Pago para la tienda.");
            }
        }

        _logger.LogInformation(
            "Linked MercadoPago seller account {UserId} (nickname {Nickname}) to store {StoreId} (mode {Mode}).",
            userId, sellerProfile.Nickname ?? "(none)", storeId, mode);

        return Result.Success;
    }

    public async Task<MercadoPagoOAuthRefreshResult> RefreshStoreCredentialsAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var app = _appSettings.Value;
        if (string.IsNullOrWhiteSpace(app.ClientSecret))
        {
            return new MercadoPagoOAuthRefreshResult(
                Refreshed: false,
                RequiresReAuthorization: true,
                Error: "MercadoPagoApplication:ClientSecret no está configurado.");
        }

        // Caller (token refresh hosted service) already RunAs(storeId); nested same-store
        // RunAs is allowed and keeps this path safe if invoked without a tenant.
        using (_tenantContext.RunAs(storeId, "mercadopago-oauth-refresh"))
        {
            // Single-flight per store: the SELECT ... FOR UPDATE row lock on the
            // store settings row prevents concurrent rotations from racing on a
            // stale refresh token. The rotated tokens are persisted atomically
            // within the same transaction.
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            var settings = await _dbContext.StoreSettings
                .FromSql($"""SELECT * FROM "StoreSettings" WHERE "StoreId" = {storeId} FOR UPDATE""")
                .SingleOrDefaultAsync(cancellationToken);

            if (settings is null
                || settings.MercadoPagoEnabled != true
                || string.IsNullOrWhiteSpace(settings.MercadoPagoRefreshTokenEncrypted))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new MercadoPagoOAuthRefreshResult(Refreshed: false, RequiresReAuthorization: false);
            }

            string refreshToken;
            try
            {
                refreshToken = await _protector.DecryptAsync(settings.MercadoPagoRefreshTokenEncrypted, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to decrypt MercadoPago refresh token for store {StoreId}.", storeId);
                await transaction.RollbackAsync(cancellationToken);
                return new MercadoPagoOAuthRefreshResult(
                    Refreshed: false,
                    RequiresReAuthorization: true,
                    Error: "No se pudo descifrar el refresh token.");
            }

            // The SDK forwards RequestOptions.AccessToken as the client_secret in
            // the refresh request; pass the marketplace app's client secret so the
            // platform can rotate the seller token (never the global static).
            var requestOptions = new RequestOptions { AccessToken = app.ClientSecret };

            OAuthTokenResult credential;
            try
            {
                credential = await RefreshAsync(app, refreshToken, requestOptions, cancellationToken);
            }
            catch (MercadoPagoApiException ex)
            {
                var requiresReAuthorization = ex.StatusCode == 400
                    || string.Equals(ex.ApiError?.Error, InvalidGrant, StringComparison.OrdinalIgnoreCase);
                _logger.LogWarning(ex,
                    "MercadoPago OAuth refresh failed for store {StoreId}. StatusCode: {StatusCode}, Error: {Error}, RequiresReAuthorization: {RequiresReAuthorization}",
                    storeId, ex.StatusCode, ex.ApiError?.Error, requiresReAuthorization);
                await transaction.RollbackAsync(cancellationToken);
                return new MercadoPagoOAuthRefreshResult(
                    Refreshed: false,
                    RequiresReAuthorization: requiresReAuthorization,
                    Error: ex.ApiError?.Error ?? ex.Message);
            }
            catch (OAuthTokenAcquisitionException ex)
            {
                var requiresReAuthorization = ex.StatusCode == 400
                    || string.Equals(ex.ErrorCode, InvalidGrant, StringComparison.OrdinalIgnoreCase);
                _logger.LogWarning(ex.InnerException ?? ex,
                    "MercadoPago OAuth refresh failed for store {StoreId}. StatusCode: {StatusCode}, Error: {Error}, RequiresReAuthorization: {RequiresReAuthorization}",
                    storeId, ex.StatusCode, ex.ErrorCode, requiresReAuthorization);
                await transaction.RollbackAsync(cancellationToken);
                return new MercadoPagoOAuthRefreshResult(
                    Refreshed: false,
                    RequiresReAuthorization: requiresReAuthorization,
                    Error: ex.ErrorCode ?? (ex.InnerException?.Message ?? ex.Message));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error refreshing MercadoPago OAuth token for store {StoreId}.", storeId);
                await transaction.RollbackAsync(cancellationToken);
                return new MercadoPagoOAuthRefreshResult(Refreshed: false, RequiresReAuthorization: false, Error: ex.Message);
            }

            if (credential is null || string.IsNullOrWhiteSpace(credential.AccessToken))
            {
                _logger.LogWarning("MercadoPago OAuth refresh returned no credential for store {StoreId}.", storeId);
                await transaction.RollbackAsync(cancellationToken);
                return new MercadoPagoOAuthRefreshResult(
                    Refreshed: false,
                    RequiresReAuthorization: true,
                    Error: "Mercado Pago no devolvió credenciales al refrescar.");
            }

            var newAccessTokenEncrypted = await _protector.EncryptAsync(credential.AccessToken, cancellationToken);
            var newRefreshTokenEncrypted = string.IsNullOrWhiteSpace(credential.RefreshToken)
                ? settings.MercadoPagoRefreshTokenEncrypted
                : await _protector.EncryptAsync(credential.RefreshToken, cancellationToken);

            settings.UpdateMercadoPagoCredentials(
                settings.MercadoPagoEnabled,
                newAccessTokenEncrypted,
                settings.MercadoPagoPublicKey,
                settings.MercadoPagoWebhookSecretEncrypted,
                settings.MercadoPagoMode,
                settings.MercadoPagoCollectorId,
                settings.MercadoPagoUserId,
                newRefreshTokenEncrypted,
                settings.MercadoPagoAuthorizedAt,
                sellerEmail: settings.MercadoPagoSellerEmail);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation("Refreshed MercadoPago OAuth credentials for store {StoreId}.", storeId);
            return new MercadoPagoOAuthRefreshResult(Refreshed: true, RequiresReAuthorization: false);
        }
    }

    // ── Credential acquisition (SDK or REST test_token) ───────────────────────
    //
    // The SDK (mercadopago-sdk 2.11.0) does not expose the `test_token` parameter
    // required to obtain sandbox credentials, so when MercadoPagoApplication:
    // UseTestToken is true (local/dev) the code exchange and refresh go through
    // the official REST endpoint POST /oauth/token with test_token=true. Both
    // paths normalize to OAuthTokenResult so persistence is shared.

    private async Task<OAuthTokenResult> ExchangeAsync(
        MercadoPagoApplicationSettings app,
        string authorizationCode,
        string redirectUri,
        CancellationToken cancellationToken)
    {
        if (!app.UseTestToken)
        {
            try
            {
                var credential = await _oauthClient.CreateOAuthCredentialAsync(
                    authorizationCode,
                    app.ClientId,
                    app.ClientSecret,
                    redirectUri,
                    requestOptions: null,
                    cancellationToken);
                return MapCredential(credential);
            }
            catch (MercadoPagoApiException ex)
            {
                throw new OAuthTokenAcquisitionException(ex.StatusCode, ex.ApiError?.Error, ex);
            }
        }

        var request = new OAuthTokenRequest
        {
            ClientId = app.ClientId,
            ClientSecret = app.ClientSecret,
            GrantType = "authorization_code",
            Code = authorizationCode,
            RedirectUri = redirectUri,
            TestToken = "true"
        };
        return await PostOAuthTokenAsync(request, cancellationToken);
    }

    private async Task<OAuthTokenResult> RefreshAsync(
        MercadoPagoApplicationSettings app,
        string refreshToken,
        RequestOptions requestOptions,
        CancellationToken cancellationToken)
    {
        if (!app.UseTestToken)
        {
            try
            {
                var credential = await _oauthClient.RefreshOAuthCredentialAsync(refreshToken, requestOptions, cancellationToken);
                return MapCredential(credential);
            }
            catch (MercadoPagoApiException ex)
            {
                throw new OAuthTokenAcquisitionException(ex.StatusCode, ex.ApiError?.Error, ex);
            }
        }

        var request = new OAuthTokenRequest
        {
            ClientId = app.ClientId,
            ClientSecret = app.ClientSecret,
            GrantType = "refresh_token",
            RefreshToken = refreshToken,
            TestToken = "true"
        };
        return await PostOAuthTokenAsync(request, cancellationToken);
    }

    private async Task<OAuthTokenResult> PostOAuthTokenAsync(
        OAuthTokenRequest request,
        CancellationToken cancellationToken)
    {
        // Do not dispose the injected HttpClient — it may be shared across calls
        // (e.g. the seller email lookup that runs right after this exchange).
        var ownsClient = _httpClient is null;
        var http = _httpClient ?? new HttpClient();
        try
        {
            var json = JsonSerializer.Serialize(request, _jsonOptions);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(OAuthTokenUrl, content, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new OAuthTokenAcquisitionException(
                    (int)response.StatusCode,
                    TryGetErrorCode(body),
                    new HttpRequestException($"MercadoPago OAuth token endpoint returned {(int)response.StatusCode}."));
            }

            var parsed = JsonSerializer.Deserialize<OAuthTokenResponse>(body, _jsonOptions);
            if (parsed is null || string.IsNullOrWhiteSpace(parsed.AccessToken))
            {
                throw new OAuthTokenAcquisitionException(
                    200, null, new InvalidOperationException("MercadoPago OAuth token endpoint returned no access_token."));
            }

            return new OAuthTokenResult(
                parsed.AccessToken,
                parsed.RefreshToken ?? string.Empty,
                parsed.PublicKey,
                parsed.UserId ?? 0,
                parsed.LiveMode);
        }
        finally
        {
            if (ownsClient)
            {
                http.Dispose();
            }
        }
    }

    private sealed record SellerProfile(string? Email, string? Nickname);

    private async Task<SellerProfile> GetSellerProfileAsync(string accessToken, CancellationToken cancellationToken)
    {
        // Do not dispose the injected HttpClient — it is shared with the OAuth exchange.
        var ownsClient = _httpClient is null;
        var http = _httpClient ?? new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.mercadopago.com/users/me");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "MercadoPago GET /users/me failed for seller lookup (status {StatusCode}). Falling back to no seller profile.",
                    (int)response.StatusCode);
                return new SellerProfile(null, null);
            }

            using var document = JsonDocument.Parse(body);
            string? email = null;
            string? nickname = null;
            if (document.RootElement.TryGetProperty("email", out var emailEl)
                && emailEl.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(emailEl.GetString()))
            {
                email = emailEl.GetString();
            }

            if (document.RootElement.TryGetProperty("nickname", out var nickEl)
                && nickEl.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(nickEl.GetString()))
            {
                nickname = nickEl.GetString();
            }

            if (email is null)
            {
                _logger.LogWarning("MercadoPago GET /users/me returned no seller email. Falling back to no seller email.");
            }

            return new SellerProfile(email, nickname);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "MercadoPago GET /users/me failed for seller lookup. Falling back to no seller profile.");
            return new SellerProfile(null, null);
        }
        finally
        {
            if (ownsClient)
            {
                http.Dispose();
            }
        }
    }

    private static OAuthTokenResult MapCredential(OAuthCredential credential)
    {
        long.TryParse(credential.UserId.ToString(), out var userId);
        return new OAuthTokenResult(
            credential.AccessToken,
            credential.RefreshToken ?? string.Empty,
            credential.PublicKey,
            userId,
            credential.LiveMode);
    }

    private static string? TryGetErrorCode(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.String)
            {
                return error.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static string AppendState(string authorizationUrl, string state)
    {
        var separator = authorizationUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{authorizationUrl}{separator}state={Uri.EscapeDataString(state)}";
    }

    /// <summary>Normalized OAuth credential shared by the SDK and REST paths.</summary>
    private sealed record OAuthTokenResult(
        string AccessToken,
        string RefreshToken,
        string? PublicKey,
        long UserId,
        bool LiveMode);

    /// <summary>Request body for POST /oauth/token (serialized as snake_case).</summary>
    private sealed class OAuthTokenRequest
    {
        public string ClientId { get; set; } = string.Empty;
        public string ClientSecret { get; set; } = string.Empty;
        public string GrantType { get; set; } = string.Empty;
        public string? Code { get; set; }
        public string? RedirectUri { get; set; }
        public string? RefreshToken { get; set; }
        public string TestToken { get; set; } = "false";
    }

    /// <summary>Response shape for POST /oauth/token (serialized as snake_case).</summary>
    private sealed class OAuthTokenResponse
    {
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
        public string? PublicKey { get; set; }
        public long? UserId { get; set; }
        public bool LiveMode { get; set; }
    }

    /// <summary>
    /// Signals a failed OAuth token acquisition (SDK or REST) with the HTTP status
    /// and error code so the caller can decide whether re-authorization is needed.
    /// </summary>
    private sealed class OAuthTokenAcquisitionException : Exception
    {
        public int? StatusCode { get; }

        public string? ErrorCode { get; }

        public OAuthTokenAcquisitionException(int? statusCode, string? errorCode, Exception inner)
            : base($"MercadoPago OAuth token acquisition failed (status {statusCode}).", inner)
        {
            StatusCode = statusCode;
            ErrorCode = errorCode;
        }
    }
}
