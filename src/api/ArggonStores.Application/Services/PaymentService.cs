using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using MercadoPago.Client.Common;
using MercadoPago.Client.Preference;
using MercadoPago.Config;
using MercadoPago.Error;
using MercadoPago.Resource.Preference;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Services;

public partial class PaymentService
{
    private const string MercadoPagoProvider = "MercadoPago";
    private const string DefaultApiBaseUrl = "http://localhost:5000";

    private readonly PosDbContext _context;
    private readonly PreferenceClient _preferenceClient;
    private readonly PosSettings _posSettings;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(
        PosDbContext context,
        PreferenceClient preferenceClient,
        PosSettings posSettings,
        ILogger<PaymentService> logger)
    {
        _context = context;
        _preferenceClient = preferenceClient;
        _posSettings = posSettings;
        _logger = logger;
    }

    public string GetPublicKey() => _posSettings.MercadoPago.PublicKey ?? string.Empty;

    public async Task<(string InitPoint, string PreferenceId)> CreatePaymentPreferenceAsync(
        Guid orderId,
        EcommerceOrder order,
        string? storefrontBaseUrl = null)
    {
        if (string.IsNullOrWhiteSpace(_posSettings.MercadoPago.AccessToken))
        {
            throw new InvalidOperationException("MercadoPago access token is not configured.");
        }

        MercadoPagoConfig.AccessToken = _posSettings.MercadoPago.AccessToken;

        var existingTransaction = await _context.PaymentTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.EcommerceOrderId == orderId && t.Provider == MercadoPagoProvider);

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
            await _context.PaymentTransactions.AddAsync(transaction);
        }

        await _context.SaveChangesAsync();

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

        MercadoPagoConfig.AccessToken = _posSettings.MercadoPago.AccessToken;

        var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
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