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

public class PaymentService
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

    public async Task<(string InitPoint, string PreferenceId)> CreatePaymentPreferenceAsync(Guid orderId, EcommerceOrder order, string? storefrontBaseUrl = null)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (orderId == Guid.Empty)
        {
            throw new InvalidOperationException("Order id is required.");
        }

        if (order.Id != Guid.Empty && order.Id != orderId)
        {
            throw new InvalidOperationException("Order id does not match the provided order.");
        }

        if (order.Status is EcommerceOrderStatus.Cancelled or EcommerceOrderStatus.Fulfilled or EcommerceOrderStatus.Failed)
        {
            throw new InvalidOperationException("Cannot create payment preference for an order that is already cancelled, fulfilled, or failed");
        }

        if (order.PaymentStatus is PaymentStatus.Paid or PaymentStatus.Refunded)
        {
            throw new InvalidOperationException("Cannot create payment preference for a paid or refunded order.");
        }

        if (string.IsNullOrWhiteSpace(_posSettings.MercadoPago.AccessToken))
        {
            throw new InvalidOperationException("MercadoPago access token is not configured.");
        }

        if (order.Items.Count == 0)
        {
            throw new InvalidOperationException("Order must contain at least one item.");
        }

        MercadoPagoConfig.AccessToken = _posSettings.MercadoPago.AccessToken;

        var paymentPreference = new PreferenceRequest
        {
            Items = order.Items.Select(item => MapPreferenceItem(item)).ToList(),
            Payer = BuildPayer(order),
            ExternalReference = orderId.ToString(),
            NotificationUrl = BuildWebhookUrl()
        };

        if (!string.IsNullOrWhiteSpace(storefrontBaseUrl))
        {
            var tokenParam = !string.IsNullOrWhiteSpace(order.OrderToken) ? $"&token={Uri.EscapeDataString(order.OrderToken)}" : "";
            paymentPreference.BackUrls = new PreferenceBackUrlsRequest
            {
                Success = $"{storefrontBaseUrl}?orderId={orderId}&paymentStatus=success{tokenParam}",
                Failure = $"{storefrontBaseUrl}?orderId={orderId}&paymentStatus=failure{tokenParam}",
                Pending = $"{storefrontBaseUrl}?orderId={orderId}&paymentStatus=pending{tokenParam}"
            };
        }

        Preference preferenceResponse;

        try
        {
            preferenceResponse = await _preferenceClient.CreateAsync(paymentPreference);
            _logger.LogInformation(
                "MercadoPago preference created successfully. OrderId: {OrderId}, PreferenceId: {PreferenceId}",
                orderId, preferenceResponse?.Id);
        }
        catch (MercadoPagoApiException ex)
        {
            _logger.LogError(
                ex,
                "MercadoPago API error creating preference. OrderId: {OrderId}, StatusCode: {StatusCode}, Error: {Error}",
                orderId, ex.StatusCode, ex.Message);
            throw new InvalidOperationException($"MercadoPago preference creation failed: {ex.StatusCode} {ex.Message}".Trim(), ex);
        }

        if (preferenceResponse is null
            || string.IsNullOrWhiteSpace(preferenceResponse.Id))
        {
            _logger.LogError(
                "MercadoPago preference response is invalid. OrderId: {OrderId}. Response is null: {IsNull}, Id: {Id}",
                orderId, preferenceResponse is null, preferenceResponse?.Id);
            throw new InvalidOperationException("MercadoPago preference response did not contain a valid preference id.");
        }

        if (string.IsNullOrWhiteSpace(preferenceResponse.InitPoint) && string.IsNullOrWhiteSpace(preferenceResponse.SandboxInitPoint))
        {
            _logger.LogError(
                "MercadoPago preference created but both InitPoint and SandboxInitPoint are null/empty. OrderId: {OrderId}, PreferenceId: {PreferenceId}",
                orderId, preferenceResponse.Id);
            throw new InvalidOperationException("MercadoPago preference response did not contain a valid init point.");
        }

        _logger.LogInformation(
            "MercadoPago preference created successfully. OrderId: {OrderId}, PreferenceId: {PreferenceId}, InitPoint: {HasInitPoint}, SandboxInitPoint: {HasSandboxInitPoint}",
            orderId, preferenceResponse.Id,
            !string.IsNullOrWhiteSpace(preferenceResponse.InitPoint),
            !string.IsNullOrWhiteSpace(preferenceResponse.SandboxInitPoint));

        var paymentTransaction = await GetOrCreatePaymentTransactionAsync(orderId, order);
        paymentTransaction.ProviderReference = preferenceResponse.Id;
        paymentTransaction.ProviderInitPoint = SelectInitPoint(preferenceResponse);
        paymentTransaction.Amount = order.Total;
        paymentTransaction.Status = PaymentStatus.Pending;
        order.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return (paymentTransaction.ProviderInitPoint, preferenceResponse.Id!);
    }

private async Task<PaymentTransaction?> GetExistingValidTransactionAsync(Guid orderId, EcommerceOrder order)
    {
        var existingFromOrder = order.PaymentTransactions
            .Where(t => string.Equals(t.Provider, MercadoPagoProvider, StringComparison.OrdinalIgnoreCase))
            .Where(t => t.Status == PaymentStatus.Pending)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefault();

        if (existingFromOrder is not null)
        {
            return existingFromOrder;
        }

        return await _context.PaymentTransactions
            .Where(t => t.EcommerceOrderId == orderId && t.Provider == MercadoPagoProvider)
            .Where(t => t.Status == PaymentStatus.Pending)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync();
    }

    private async Task<PaymentTransaction> GetOrCreatePaymentTransactionAsync(Guid orderId, EcommerceOrder order)
    {
        var inMemoryTransaction = order.PaymentTransactions
            .Where(t => string.Equals(t.Provider, MercadoPagoProvider, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefault();

        if (inMemoryTransaction is not null)
        {
            return inMemoryTransaction;
        }

        var persistedTransaction = await _context.PaymentTransactions
            .Where(t => t.EcommerceOrderId == orderId && t.Provider == MercadoPagoProvider)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync();

        if (persistedTransaction is not null)
        {
            return persistedTransaction;
        }

        var newTransaction = new PaymentTransaction
        {
            Id = Guid.NewGuid(),
            EcommerceOrderId = orderId,
            Provider = MercadoPagoProvider,
            Amount = order.Total,
            Status = PaymentStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await _context.PaymentTransactions.AddAsync(newTransaction);
        return newTransaction;
    }

    private PreferencePayerRequest BuildPayer(EcommerceOrder order)
    {
        var (firstName, lastName) = SplitName(order.CustomerName);

        return new PreferencePayerRequest
        {
            Name = firstName,
            Surname = lastName,
            Email = order.CustomerEmail,
            Phone = string.IsNullOrWhiteSpace(order.CustomerPhone)
                ? null
                : BuildPhone(order.CustomerPhone),
            Address = BuildAddress(order)
        };
    }

    private AddressRequest? BuildAddress(EcommerceOrder order)
    {
        if (string.IsNullOrWhiteSpace(order.ShippingAddressLine1)
            && string.IsNullOrWhiteSpace(order.PostalCode))
        {
            return null;
        }

        return new AddressRequest
        {
            StreetName = order.ShippingAddressLine1,
            ZipCode = order.PostalCode
        };
    }

    private static PhoneRequest BuildPhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());

        if (digits.Length <= 2)
        {
            return new PhoneRequest
            {
                Number = digits
            };
        }

        return new PhoneRequest
        {
            AreaCode = digits[..2],
            Number = digits[2..]
        };
    }

    private PreferenceItemRequest MapPreferenceItem(EcommerceOrderItem item)
    {
        var hasFractionalQuantity = item.Quantity % 1 != 0;
        var quantity = hasFractionalQuantity ? 1 : Math.Max(1, decimal.ToInt32(decimal.Truncate(item.Quantity)));
        var title = hasFractionalQuantity
            ? $"{item.ProductName} ({item.Quantity:0.###})"
            : item.ProductName;

        return new PreferenceItemRequest
        {
            Id = item.ProductId.ToString(),
            Title = title,
            Description = string.IsNullOrWhiteSpace(item.Barcode) ? item.ProductName : $"Barcode: {item.Barcode}",
            CurrencyId = ResolveCurrencyCode(),
            Quantity = quantity,
            UnitPrice = RoundMoney(hasFractionalQuantity ? item.LineTotal : item.UnitPrice)
        };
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

    private static (string FirstName, string Surname) SplitName(string customerName)
    {
        var parts = customerName
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 0)
        {
            return ("Cliente", "ArggonStores");
        }

        if (parts.Length == 1)
        {
            return (parts[0], "ArggonStores");
        }

        return (parts[0], string.Join(' ', parts.Skip(1)));
    }

    private string ResolveApiBaseUrl()
    {
        var configuredValue = Environment.GetEnvironmentVariable("ARGGONSTORES_API_BASE_URL");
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

        _logger.LogInformation(
            "SelectInitPoint - Mode: {Mode}, Returned: {InitPoint}",
            _posSettings.MercadoPago.Mode, initPoint);

        return initPoint;
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }

}
