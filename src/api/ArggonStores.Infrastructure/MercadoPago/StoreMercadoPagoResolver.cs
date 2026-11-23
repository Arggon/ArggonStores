using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.MercadoPago;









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







#pragma warning disable CS0618
            var webhookSecret = _posSettings.MercadoPago.WebhookSecret ?? string.Empty;
#pragma warning restore CS0618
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






#pragma warning disable CS0618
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
#pragma warning restore CS0618

        return null;
    }
}
