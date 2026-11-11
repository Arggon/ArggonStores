using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using MercadoPago.Client;
using MercadoPago.Client.Common;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
using MercadoPago.Error;
using MercadoPago.Resource.Preference;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Payments;

public class MercadoPagoGateway : IMercadoPagoGateway
{
    private const string DefaultApiBaseUrl = "http://localhost:5000";

    private readonly IStoreMercadoPagoResolver _resolver;
    private readonly PosSettings _posSettings;
    private readonly PreferenceClient _preferenceClient;
    private readonly PaymentClient _paymentClient;
    private readonly ILogger<MercadoPagoGateway> _logger;

    public MercadoPagoGateway(
        IStoreMercadoPagoResolver resolver,
        IOptions<PosSettings> posSettings,
        PreferenceClient preferenceClient,
        PaymentClient paymentClient,
        ILogger<MercadoPagoGateway> logger)
    {
        _resolver = resolver;
        _posSettings = posSettings.Value;
        _preferenceClient = preferenceClient;
        _paymentClient = paymentClient;
        _logger = logger;
    }

    // CS0618 deliberate: the deprecated global block is the legacy public-key source kept
    // for the rollback path (design D6). Preference/card-payment runtime already resolves
    // per-store credentials via IStoreMercadoPagoResolver; rewiring this getter to the
    // per-store public key would change behavior and is out of scope here.
#pragma warning disable CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
    public string GetPublicKey() => _posSettings.MercadoPago.PublicKey ?? string.Empty;
#pragma warning restore CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)

    public async Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(
        Guid storeId,
        MercadoPagoPreferenceRequest request,
        CancellationToken cancellationToken = default)
    {
        var credentials = await _resolver.ResolveAsync(storeId, cancellationToken);
        if (credentials is null)
        {
            throw new InvalidOperationException("MercadoPago access token is not configured.");
        }

        var requestOptions = new RequestOptions { AccessToken = credentials.AccessToken };

        var paymentRequest = new PreferenceRequest
        {
            Items = request.Items.Select(item => new PreferenceItemRequest
            {
                Id = item.ExternalId,
                Title = item.Title,
                Description = item.Description,
                CurrencyId = ResolveCurrencyCode(),
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice
            }).ToList(),
            Payer = string.IsNullOrWhiteSpace(request.PayerFirstName)
                ? null
                : new PreferencePayerRequest
                {
                    Name = request.PayerFirstName,
                    Surname = request.PayerSurname
                },
            ExternalReference = request.ExternalReference,
            NotificationUrl = BuildWebhookUrl(storeId)
        };
        ApplyBackUrls(paymentRequest, request);
        if (request.ExpiresAt is { } expiresAt)
        {
            // The SDK serializes DateTime as yyyy-MM-dd'T'HH:mm:ss.fffK; a UTC kind
            // gives the explicit "Z" offset MP accepts.
            paymentRequest.Expires = true;
            paymentRequest.ExpirationDateTo = expiresAt.UtcDateTime;
        }

        Preference preferenceResponse;

        try
        {
            preferenceResponse = await _preferenceClient.CreateAsync(paymentRequest, requestOptions, cancellationToken);
            _logger.LogInformation(
                "MercadoPago preference created. ExternalRef: {ExternalRef}, PreferenceId: {PreferenceId}, StoreId: {StoreId}",
                request.ExternalReference, preferenceResponse?.Id, storeId);
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogError(ex,
                "MercadoPago API error. StatusCode: {StatusCode}, Error: {Error}",
                ex.StatusCode, ex.Message);
            throw new InvalidOperationException($"MercadoPago preference creation failed: {ex.StatusCode} {ex.Message}".Trim(), ex);
        }

        if (preferenceResponse is null || string.IsNullOrWhiteSpace(preferenceResponse.Id))
        {
            throw new InvalidOperationException("MercadoPago preference response did not contain a valid preference id.");
        }

        return new MercadoPagoPreferenceResult
        {
            InitPoint = SelectInitPoint(preferenceResponse, credentials.Mode),
            PreferenceId = preferenceResponse.Id
        };
    }

    public async Task<MercadoPagoPreferenceResult?> GetPreferenceAsync(
        Guid storeId,
        string preferenceId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(preferenceId))
        {
            return null;
        }

        var credentials = await _resolver.ResolveAsync(storeId, cancellationToken);
        if (credentials is null)
        {
            return null;
        }

        var requestOptions = new RequestOptions { AccessToken = credentials.AccessToken };

        try
        {
            var preference = await _preferenceClient.GetAsync(preferenceId, requestOptions, cancellationToken);
            if (preference is null || string.IsNullOrWhiteSpace(preference.Id))
            {
                return null;
            }

            var initPoint = SelectInitPoint(preference, credentials.Mode);
            if (string.IsNullOrWhiteSpace(initPoint))
            {
                return null;
            }

            return new MercadoPagoPreferenceResult
            {
                InitPoint = initPoint,
                PreferenceId = preference.Id
            };
        }
        catch (MercadoPagoApiException ex) when (ex.StatusCode == 404)
        {
            _logger.LogInformation(
                "MercadoPago preference {PreferenceId} not found for store {StoreId}; will create a new one.",
                preferenceId, storeId);
            return null;
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogWarning(ex,
                "MercadoPago preference get failed for {PreferenceId}. StatusCode: {StatusCode}",
                preferenceId, ex.StatusCode);
            return null;
        }
    }

    public async Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(
        Guid storeId,
        MercadoPagoCardPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var credentials = await _resolver.ResolveAsync(storeId, cancellationToken);
        if (credentials is null)
        {
            return new MercadoPagoCardPaymentResult { ErrorMessage = "MercadoPago access token is not configured." };
        }

        var requestOptions = new RequestOptions { AccessToken = credentials.AccessToken };

        try
        {
            var paymentRequest = new PaymentCreateRequest
            {
                Token = request.Token,
                PaymentMethodId = request.PaymentMethodId,
                Installments = request.Installments,
                IssuerId = request.IssuerId,
                TransactionAmount = request.Amount,
                ExternalReference = request.ExternalReference,
                Description = $"Venta POS ArggonStores - Ref: {request.ExternalReference}",
                BinaryMode = true,
                Payer = new PaymentPayerRequest
                {
                    Email = ResolvePayerEmail(request.PayerEmail, credentials),
                }
            };

            var payment = await _paymentClient.CreateAsync(paymentRequest, requestOptions, cancellationToken);

            if (payment is null)
            {
                return new MercadoPagoCardPaymentResult { ErrorMessage = "No se recibió respuesta de Mercado Pago." };
            }

            var isApproved = string.Equals(payment.Status, "approved", StringComparison.OrdinalIgnoreCase);

            if (isApproved)
            {
                return new MercadoPagoCardPaymentResult { Success = true, PaymentId = payment.Id, StatusDetail = payment.StatusDetail };
            }

            return new MercadoPagoCardPaymentResult
            {
                PaymentId = payment.Id,
                StatusDetail = payment.StatusDetail,
                ErrorMessage = $"Pago {payment.Status}: {payment.StatusDetail}"
            };
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogError(ex,
                "MercadoPago API error processing card payment. StatusCode: {StatusCode}, Error: {Error}",
                ex.StatusCode, ex.Message);
            return new MercadoPagoCardPaymentResult { ErrorMessage = $"Error de Mercado Pago: {ex.StatusCode} {ex.Message}".Trim() };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error processing card payment.");
            return new MercadoPagoCardPaymentResult { ErrorMessage = $"Error inesperado: {ex.Message}" };
        }
    }

    private string ResolveCurrencyCode()
    {
        return string.IsNullOrWhiteSpace(_posSettings.CurrencyCode)
            ? PosSettings.DefaultCurrencyCode
            : _posSettings.CurrencyCode.Trim().ToUpperInvariant();
    }

    // MercadoPago rejects payments mixing test and real users (statusDetail 145 /
    // "Invalid users involved"): the card token is created against the sandbox public
    // key, so the payer email must also belong to a test user. In sandbox the store's
    // seller email (a @testuser.com address) is authoritative and the brick-supplied
    // email is ignored; in prod the brick email (or seller email fallback) is used.
    private static string ResolvePayerEmail(string? payerEmail, StoreMercadoPagoCredentials credentials)
    {
        var isSandboxMode = string.Equals(credentials.Mode, "sandbox", StringComparison.OrdinalIgnoreCase);

        if (isSandboxMode)
        {
            return string.IsNullOrWhiteSpace(credentials.SellerEmail)
                ? "cliente@pos.arggonstores.com"
                : credentials.SellerEmail;
        }

        return payerEmail
            ?? (string.IsNullOrWhiteSpace(credentials.SellerEmail) ? "cliente@pos.arggonstores.com" : credentials.SellerEmail);
    }

    private string BuildWebhookUrl(Guid storeId)
    {
        return $"{ResolveApiBaseUrl()}/api/webhooks/mercadopago?cliente={storeId}";
    }

    // #884: send the shopper back to the store's order status page after paying.
    // The base URL comes only from PosSettings:StorefrontBaseUrl (never the request
    // Host). The return page treats orderId/paymentStatus as navigation hints and
    // reads the real state from our API with the order token; the webhook stays the
    // source of truth for payment.
    // #892: the account "Pagar ahora" flow returns to /account/orders/{id}, which
    // loads the order for the signed-in customer from our API; paymentStatus is
    // only a hint there too.
    private void ApplyBackUrls(PreferenceRequest preference, MercadoPagoPreferenceRequest request)
    {
        if (string.IsNullOrWhiteSpace(_posSettings.StorefrontBaseUrl)
            || !Uri.TryCreate(_posSettings.StorefrontBaseUrl.Trim(), UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp))
        {
            return;
        }

        var baseUrl = NormalizeBaseUrl(_posSettings.StorefrontBaseUrl, string.Empty);
        string returnPage;
        if (request.StorefrontReturn is { } storefrontReturn)
        {
            if (string.IsNullOrWhiteSpace(storefrontReturn.StoreSubdomain))
            {
                return;
            }

            returnPage = $"{baseUrl}/marketplace/stores/"
                + $"{Uri.EscapeDataString(storefrontReturn.StoreSubdomain.Trim())}?orderId={storefrontReturn.OrderId}&paymentStatus=";
        }
        else if (request.AccountReturnOrderId is { } accountOrderId)
        {
            returnPage = $"{baseUrl}/account/orders/{accountOrderId}?paymentStatus=";
        }
        else
        {
            return;
        }

        preference.BackUrls = new PreferenceBackUrlsRequest
        {
            Success = returnPage + "success",
            Pending = returnPage + "pending",
            Failure = returnPage + "failure"
        };

        // MP rejects auto_return unless back_urls.success is https.
        if (baseUri.Scheme == Uri.UriSchemeHttps)
        {
            preference.AutoReturn = "approved";
        }
    }

    private string ResolveApiBaseUrl()
    {
        var configuredValue = _posSettings.ApiBaseUrl;
        return NormalizeBaseUrl(configuredValue, DefaultApiBaseUrl);
    }

    private static string NormalizeBaseUrl(string? configuredValue, string fallback)
    {
        return string.IsNullOrWhiteSpace(configuredValue)
            ? fallback
            : configuredValue.Trim().TrimEnd('/');
    }

    private string SelectInitPoint(Preference preferenceResponse, string mode)
    {
        var isSandboxMode = string.Equals(mode, "sandbox", StringComparison.OrdinalIgnoreCase);

        var initPoint = isSandboxMode && !string.IsNullOrWhiteSpace(preferenceResponse.SandboxInitPoint)
            ? preferenceResponse.SandboxInitPoint
            : preferenceResponse.InitPoint;

        return initPoint ?? string.Empty;
    }
}
