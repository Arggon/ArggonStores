using ArggonStores.Domain.Abstractions;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using MercadoPago.Client.Common;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
using MercadoPago.Config;
using MercadoPago.Error;
using MercadoPago.Resource.Preference;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Payments;

public class PaymentService : IPaymentService
{
    private const string MercadoPagoProvider = "MercadoPago";
    private const string DefaultApiBaseUrl = "http://localhost:5000";

    private readonly IPaymentTransactionRepository _paymentTransactionRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly PreferenceClient _preferenceClient;
    private readonly PaymentClient _paymentClient;
    private readonly PosSettings _posSettings;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(
        IPaymentTransactionRepository paymentTransactionRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        PreferenceClient preferenceClient,
        PaymentClient paymentClient,
        PosSettings posSettings,
        ILogger<PaymentService> logger)
    {
        _paymentTransactionRepository = paymentTransactionRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _preferenceClient = preferenceClient;
        _paymentClient = paymentClient;
        _posSettings = posSettings;
        _logger = logger;
    }

    public string GetPublicKey() => _posSettings.MercadoPago.PublicKey ?? string.Empty;

    public async Task<PaymentTransaction?> GetTransactionByOrderIdAsync(Guid orderId)
    {
        return await _paymentTransactionRepository.GetByOrderIdAsync(orderId);
    }

    public async Task<(string InitPoint, string PreferenceId)> CreatePaymentPreferenceAsync(
        Guid orderId,
        EcommerceOrder order,
        string? storefrontBaseUrl = null)
    {
        if (string.IsNullOrWhiteSpace(_posSettings.MercadoPago.AccessToken))
        {
            throw new InvalidOperationException("MercadoPago access token is not configured.");
        }

        MercadoPago.Config.MercadoPagoConfig.AccessToken = _posSettings.MercadoPago.AccessToken;

        var existingTransaction = await _paymentTransactionRepository.GetByOrderIdAsync(orderId);

        if (existingTransaction?.Status == PaymentStatus.Paid)
        {
            throw new InvalidOperationException("Cannot create payment preference for a paid order.");
        }

        var transaction = existingTransaction ?? new PaymentTransaction
        {
            Id = Guid.NewGuid(),
            EcommerceOrderId = orderId,
            Provider = MercadoPagoProvider,
            Status = PaymentStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        var items = order.Items.Select(item => new PreferenceItemRequest
        {
            Id = item.Barcode ?? item.ProductId.ToString(),
            Title = item.ProductName,
            Description = $"Ref: {orderId}",
            CurrencyId = ResolveCurrencyCode(),
            Quantity = (int)item.Quantity,
            UnitPrice = item.UnitPrice
        }).ToList();

        var paymentRequest = new PreferenceRequest
        {
            Items = items,
            ExternalReference = orderId.ToString(),
            NotificationUrl = BuildWebhookUrl()
        };

        Preference preferenceResponse;

        try
        {
            preferenceResponse = await _preferenceClient.CreateAsync(paymentRequest);
            _logger.LogInformation(
                "MercadoPago preference created for order {OrderId}. PreferenceId: {PreferenceId}",
                orderId, preferenceResponse?.Id);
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

        transaction.ProviderReference = preferenceResponse.Id;
        transaction.Amount = order.Total;

        if (existingTransaction is null)
        {
            await _paymentTransactionRepository.AddAsync(transaction);
        }

        await _unitOfWork.SaveChangesAsync();

        var initPoint = SelectInitPoint(preferenceResponse);
        return (initPoint, preferenceResponse.Id);
    }

    public async Task<(string InitPoint, string PreferenceId)> CreatePosPaymentPreferenceAsync(
        decimal amount,
        string externalReference,
        Guid userId)
    {
        if (string.IsNullOrWhiteSpace(_posSettings.MercadoPago.AccessToken))
        {
            throw new InvalidOperationException("MercadoPago access token is not configured.");
        }

        if (amount <= 0)
        {
            throw new InvalidOperationException("Amount must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(externalReference))
        {
            externalReference = Guid.NewGuid().ToString();
        }

        MercadoPago.Config.MercadoPagoConfig.AccessToken = _posSettings.MercadoPago.AccessToken;

        var user = await _userRepository.GetByIdAsync(userId);
        var (firstName, surname) = SplitFullName(user?.FullName);

        var paymentPreference = new PreferenceRequest
        {
            Items = new List<PreferenceItemRequest>
            {
                new PreferenceItemRequest
                {
                    Id = "pos-sale",
                    Title = "Venta POS ArggonStores",
                    Description = $"Venta en punto de venta - Ref: {externalReference}",
                    CurrencyId = ResolveCurrencyCode(),
                    Quantity = 1,
                    UnitPrice = amount
                }
            },
            Payer = new PreferencePayerRequest
            {
                Name = firstName,
                Surname = surname
            },
            ExternalReference = externalReference,
            NotificationUrl = BuildWebhookUrl()
        };

        Preference preferenceResponse;

        try
        {
            preferenceResponse = await _preferenceClient.CreateAsync(paymentPreference);
            _logger.LogInformation(
                "POS MercadoPago preference created. ExternalRef: {ExternalRef}, PreferenceId: {PreferenceId}",
                externalReference, preferenceResponse?.Id);
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogError(ex,
                "MercadoPago API error creating POS preference. StatusCode: {StatusCode}, Error: {Error}",
                ex.StatusCode, ex.Message);
            throw new InvalidOperationException($"MercadoPago preference creation failed: {ex.StatusCode} {ex.Message}".Trim(), ex);
        }

        if (preferenceResponse is null || string.IsNullOrWhiteSpace(preferenceResponse.Id))
        {
            throw new InvalidOperationException("MercadoPago preference response did not contain a valid preference id.");
        }

        var initPoint = SelectInitPoint(preferenceResponse);

        return (initPoint, preferenceResponse.Id);
    }

    public async Task<(bool Success, long? PaymentId, string? StatusDetail, string? ErrorMessage)> ProcessCardPaymentAsync(
        string token,
        string paymentMethodId,
        int installments,
        string? issuerId,
        string? payerEmail,
        decimal amount,
        string externalReference)
    {
        if (string.IsNullOrWhiteSpace(_posSettings.MercadoPago.AccessToken))
        {
            return (false, null, null, "MercadoPago access token is not configured.");
        }

        MercadoPago.Config.MercadoPagoConfig.AccessToken = _posSettings.MercadoPago.AccessToken;

        try
        {
            var paymentRequest = new PaymentCreateRequest
            {
                Token = token,
                PaymentMethodId = paymentMethodId,
                Installments = installments,
                IssuerId = issuerId,
                TransactionAmount = amount,
                ExternalReference = externalReference,
                Description = $"Venta POS ArggonStores - Ref: {externalReference}",
                BinaryMode = true,
                Payer = new PaymentPayerRequest
                {
                    Email = payerEmail ?? "cliente@pos.arggonstores.com",
                }
            };

            var payment = await _paymentClient.CreateAsync(paymentRequest);

            if (payment is null)
            {
                return (false, null, null, "No se recibió respuesta de MercadoPago.");
            }

            var isApproved = string.Equals(payment.Status, "approved", StringComparison.OrdinalIgnoreCase);

            if (isApproved)
            {
                return (true, payment.Id, payment.StatusDetail, null);
            }

            return (false, payment.Id, payment.StatusDetail, $"Pago {payment.Status}: {payment.StatusDetail}");
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogError(ex,
                "MercadoPago API error processing card payment. StatusCode: {StatusCode}, Error: {Error}",
                ex.StatusCode, ex.Message);
            return (false, null, null, $"Error de MercadoPago: {ex.StatusCode} {ex.Message}".Trim());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error processing card payment.");
            return (false, null, null, $"Error inesperado: {ex.Message}");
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

    private static (string FirstName, string Surname) SplitFullName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return ("Cliente", "POS");
        }

        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return ("Cliente", "POS");
        }

        if (parts.Length == 1)
        {
            return (parts[0], "POS");
        }

        return (parts[0], string.Join(' ', parts.Skip(1)));
    }
}
