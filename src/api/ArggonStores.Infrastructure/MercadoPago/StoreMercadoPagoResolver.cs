using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.MercadoPago;

/// <summary>
/// Resolves a store's MercadoPago credentials for runtime use. Reads the store's
/// <see cref="ArggonStores.Domain.Entities.StoreSettings"/> via <see cref="PosDbContext"/>,
/// decrypts the secret columns in memory and returns the credentials needed to build a
/// per-request <c>RequestOptions { AccessToken = ... }</c>. Returns <see langword="null"/>
/// when the store has no configured credentials so the caller can treat it as MercadoPago
/// disabled (same behavior as today's missing-token path).
/// </summary>
public sealed class StoreMercadoPagoResolver : IStoreMercadoPagoResolver
{
    private const string DefaultMode = "sandbox";

    private readonly PosDbContext _dbContext;
    private readonly IStoreCredentialProtector _protector;
    private readonly PosSettings _posSettings;

    public StoreMercadoPagoResolver(
        PosDbContext dbContext,
        IStoreCredentialProtector protector,
        IOptions<PosSettings> posSettings)
    {
        _dbContext = dbContext;
        _protector = protector;
        _posSettings = posSettings.Value;
    }

    public async Task<StoreMercadoPagoCredentials?> ResolveAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.StoreId == storeId, cancellationToken);

        if (settings is not null
            && settings.MercadoPagoEnabled == true
            && !string.IsNullOrWhiteSpace(settings.MercadoPagoAccessTokenEncrypted))
        {
            var accessToken = await _protector.DecryptAsync(settings.MercadoPagoAccessTokenEncrypted, cancellationToken);

            // The webhook secret is application-level (generated in the app panel →
            // Webhooks → Configurar notificaciones, same for every seller of the
            // marketplace), so a store's own value wins when present and otherwise the
            // global platform secret is used to validate notification signatures.
            // CS0618 deliberate: the global block is read only as the webhook-secret
            // fallback (design D6), not as payment credentials.
#pragma warning disable CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
            var webhookSecret = _posSettings.MercadoPago.WebhookSecret ?? string.Empty;
#pragma warning restore CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
            if (!string.IsNullOrWhiteSpace(settings.MercadoPagoWebhookSecretEncrypted))
            {
                webhookSecret = await _protector.DecryptAsync(settings.MercadoPagoWebhookSecretEncrypted, cancellationToken);
            }

            return new StoreMercadoPagoCredentials
            {
                AccessToken = accessToken,
                PublicKey = settings.MercadoPagoPublicKey ?? string.Empty,
                WebhookSecret = webhookSecret,
                Mode = string.IsNullOrWhiteSpace(settings.MercadoPagoMode) ? DefaultMode : settings.MercadoPagoMode,
                SellerEmail = settings.MercadoPagoSellerEmail ?? string.Empty,
                CollectorId = settings.MercadoPagoCollectorId,
                UserId = settings.MercadoPagoUserId
            };
        }

        // Rollback fallback (design D6, Migration Plan step 6): when the deprecated global
        // PosSettings.MercadoPago block is explicitly enabled and the store has no per-store
        // credentials, serve the global credentials so payment/webhook runtime keeps working
        // while per-store rollout is incomplete. The block is kept (deprecated, not deleted)
        // solely for this rollback path.
#pragma warning disable CS0618 // Type or member is obsolete
        if (_posSettings.MercadoPago.FallbackEnabled
            && _posSettings.MercadoPago.Enabled
            && !string.IsNullOrWhiteSpace(_posSettings.MercadoPago.AccessToken))
        {
            return new StoreMercadoPagoCredentials
            {
                AccessToken = _posSettings.MercadoPago.AccessToken,
                PublicKey = _posSettings.MercadoPago.PublicKey ?? string.Empty,
                WebhookSecret = _posSettings.MercadoPago.WebhookSecret ?? string.Empty,
                Mode = string.IsNullOrWhiteSpace(_posSettings.MercadoPago.Mode) ? DefaultMode : _posSettings.MercadoPago.Mode
            };
        }
#pragma warning restore CS0618 // Type or member is obsolete

        return null;
    }
}
