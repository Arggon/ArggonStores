using ArggonStores.Application.Payments;
using ArggonStores.Domain.Configuration;
using MercadoPago.Client.Common;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
using MercadoPago.Config;
using MercadoPago.Error;
using MercadoPago.Resource.Preference;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Payments;

public class MercadoPagoGateway : IMercadoPagoGateway
{
    private const string DefaultApiBaseUrl = "http://localhost:5000";

    private readonly PosSettings _posSettings;
    private readonly PreferenceClient _preferenceClient;
    private readonly PaymentClient _paymentClient;
    private readonly ILogger<MercadoPagoGateway> _logger;

    public MercadoPagoGateway(
        IOptions<PosSettings> posSettings,
        PreferenceClient preferenceClient,
        PaymentClient paymentClient,
        ILogger<MercadoPagoGateway> logger)
    {
        _posSettings = posSettings.Value;
        _preferenceClient = preferenceClient;
        _paymentClient = paymentClient;
        _logger = logger;
    }

    public string GetPublicKey() => _posSettings.MercadoPago.PublicKey ?? string.Empty;

    public async Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(MercadoPagoPreferenceRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_posSettings.MercadoPago.AccessToken))
        {
            throw new InvalidOperationException("MercadoPago access token is not configured.");
        }

        MercadoPagoConfig.AccessToken = _posSettings.MercadoPago.AccessToken;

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
            NotificationUrl = BuildWebhookUrl()
        };

        Preference preferenceResponse;

        try
        {
            preferenceResponse = await _preferenceClient.CreateAsync(paymentRequest);
            _logger.LogInformation(
                "MercadoPago preference created. ExternalRef: {ExternalRef}, PreferenceId: {PreferenceId}",
                request.ExternalReference, preferenceResponse?.Id);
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
            InitPoint = SelectInitPoint(preferenceResponse),
            PreferenceId = preferenceResponse.Id
        };
    }

    public async Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(MercadoPagoCardPaymentRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_posSettings.MercadoPago.AccessToken))
        {
            return new MercadoPagoCardPaymentResult { ErrorMessage = "MercadoPago access token is not configured." };
        }

        MercadoPagoConfig.AccessToken = _posSettings.MercadoPago.AccessToken;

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
                    Email = request.PayerEmail ?? "cliente@pos.arggonstores.com",
                }
            };

            var payment = await _paymentClient.CreateAsync(paymentRequest);

            if (payment is null)
            {
                return new MercadoPagoCardPaymentResult { ErrorMessage = "No se recibió respuesta de MercadoPago." };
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
            return new MercadoPagoCardPaymentResult { ErrorMessage = $"Error de MercadoPago: {ex.StatusCode} {ex.Message}".Trim() };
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
            ? "ARS"
            : _posSettings.CurrencyCode.Trim().ToUpperInvariant();
    }

    private string BuildWebhookUrl()
    {
        return $"{ResolveApiBaseUrl()}/api/webhooks/mercadopago";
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

    private string SelectInitPoint(Preference preferenceResponse)
    {
        var isSandboxMode = string.Equals(_posSettings.MercadoPago.Mode, "sandbox", StringComparison.OrdinalIgnoreCase);

        var initPoint = isSandboxMode && !string.IsNullOrWhiteSpace(preferenceResponse.SandboxInitPoint)
            ? preferenceResponse.SandboxInitPoint
            : preferenceResponse.InitPoint;

        return initPoint ?? string.Empty;
    }
}
