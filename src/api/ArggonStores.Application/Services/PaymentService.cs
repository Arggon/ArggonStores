using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class PaymentService
{
    private const string MercadoPagoProvider = "MercadoPago";
    private const string DefaultStorefrontBaseUrl = "http://localhost:5173";
    private const string DefaultApiBaseUrl = "http://localhost:5000";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly PosDbContext _context;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly PosSettings _posSettings;

    public PaymentService(PosDbContext context, IHttpClientFactory httpClientFactory, PosSettings posSettings)
    {
        _context = context;
        _httpClientFactory = httpClientFactory;
        _posSettings = posSettings;
    }

    public async Task<string> CreatePaymentPreferenceAsync(Guid orderId, EcommerceOrder order)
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

        if (string.IsNullOrWhiteSpace(_posSettings.MercadoPago.AccessToken))
        {
            throw new InvalidOperationException("MercadoPago access token is not configured.");
        }

        if (order.PaymentStatus == PaymentStatus.Paid)
        {
            throw new InvalidOperationException("Cannot create payment preference for a paid order.");
        }

        if (order.Items.Count == 0)
        {
            throw new InvalidOperationException("Order must contain at least one item.");
        }

        var statusPageBaseUrl = ResolveStorefrontBaseUrl();
        var paymentPreference = new MercadoPagoPreferenceRequest
        {
            Items = order.Items.Select(item => MapPreferenceItem(item)).ToList(),
            Payer = BuildPayer(order),
            PaymentMethods = new MercadoPagoPaymentMethodsRequest
            {
                Installments = 12,
                ExcludedPaymentTypes =
                [
                    new MercadoPagoIdRequest("atm")
                ]
            },
            BackUrls = new MercadoPagoBackUrlsRequest
            {
                Success = BuildOrderStatusUrl(statusPageBaseUrl, orderId, "success"),
                Failure = BuildOrderStatusUrl(statusPageBaseUrl, orderId, "failure"),
                Pending = BuildOrderStatusUrl(statusPageBaseUrl, orderId, "pending")
            },
            ExternalReference = orderId.ToString(),
            NotificationUrl = BuildWebhookUrl(),
            AutoReturn = "approved"
        };

        var client = _httpClientFactory.CreateClient(MercadoPagoProvider);
        using var response = await client.PostAsJsonAsync("/checkout/preferences", paymentPreference, SerializerOptions);
        var responseContent = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"MercadoPago preference creation failed: {(int)response.StatusCode} {response.ReasonPhrase}. {responseContent}".Trim());
        }

        var preferenceResponse = JsonSerializer.Deserialize<MercadoPagoPreferenceResponse>(responseContent, SerializerOptions);
        if (preferenceResponse is null
            || string.IsNullOrWhiteSpace(preferenceResponse.Id)
            || string.IsNullOrWhiteSpace(preferenceResponse.InitPoint))
        {
            throw new InvalidOperationException("MercadoPago preference response did not contain a valid preference id or init_point.");
        }

        var paymentTransaction = await GetOrCreatePaymentTransactionAsync(orderId, order);
        paymentTransaction.ProviderReference = preferenceResponse.Id;
        paymentTransaction.Amount = order.Total;
        paymentTransaction.Status = PaymentStatus.Pending;
        order.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return SelectInitPoint(preferenceResponse);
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

    private MercadoPagoPayerRequest BuildPayer(EcommerceOrder order)
    {
        var (firstName, lastName) = SplitName(order.CustomerName);

        return new MercadoPagoPayerRequest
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

    private MercadoPagoAddressRequest? BuildAddress(EcommerceOrder order)
    {
        if (string.IsNullOrWhiteSpace(order.ShippingAddressLine1)
            && string.IsNullOrWhiteSpace(order.PostalCode))
        {
            return null;
        }

        return new MercadoPagoAddressRequest
        {
            StreetName = order.ShippingAddressLine1,
            ZipCode = order.PostalCode
        };
    }

    private static MercadoPagoPhoneRequest BuildPhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());

        if (digits.Length <= 2)
        {
            return new MercadoPagoPhoneRequest
            {
                Number = digits
            };
        }

        return new MercadoPagoPhoneRequest
        {
            AreaCode = digits[..2],
            Number = digits[2..]
        };
    }

    private MercadoPagoItemRequest MapPreferenceItem(EcommerceOrderItem item)
    {
        var hasFractionalQuantity = item.Quantity % 1 != 0;
        var quantity = hasFractionalQuantity ? 1 : Math.Max(1, decimal.ToInt32(decimal.Truncate(item.Quantity)));
        var title = hasFractionalQuantity
            ? $"{item.ProductName} ({item.Quantity:0.###})"
            : item.ProductName;

        return new MercadoPagoItemRequest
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

    private static string BuildOrderStatusUrl(string storefrontBaseUrl, Guid orderId, string paymentState)
    {
        var builder = new UriBuilder($"{storefrontBaseUrl}/storefront")
        {
            Query = $"orderId={Uri.EscapeDataString(orderId.ToString())}&paymentStatus={Uri.EscapeDataString(paymentState)}"
        };

        return builder.Uri.ToString();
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

    private string ResolveStorefrontBaseUrl()
    {
        var configuredValue = Environment.GetEnvironmentVariable("ARGGONSTORES_STOREFRONT_BASE_URL");
        return NormalizeBaseUrl(configuredValue, DefaultStorefrontBaseUrl);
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

    private static string SelectInitPoint(MercadoPagoPreferenceResponse preferenceResponse)
    {
        return !preferenceResponse.LiveMode
            && !string.IsNullOrWhiteSpace(preferenceResponse.SandboxInitPoint)
            ? preferenceResponse.SandboxInitPoint
            : preferenceResponse.InitPoint;
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }

    private sealed class MercadoPagoPreferenceRequest
    {
        [JsonPropertyName("items")]
        public List<MercadoPagoItemRequest> Items { get; set; } = [];

        [JsonPropertyName("payer")]
        public MercadoPagoPayerRequest Payer { get; set; } = null!;

        [JsonPropertyName("payment_methods")]
        public MercadoPagoPaymentMethodsRequest PaymentMethods { get; set; } = new();

        [JsonPropertyName("back_urls")]
        public MercadoPagoBackUrlsRequest BackUrls { get; set; } = new();

        [JsonPropertyName("external_reference")]
        public string ExternalReference { get; set; } = string.Empty;

        [JsonPropertyName("notification_url")]
        public string NotificationUrl { get; set; } = string.Empty;

        [JsonPropertyName("auto_return")]
        public string AutoReturn { get; set; } = "approved";
    }

    private sealed class MercadoPagoItemRequest
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        [JsonPropertyName("currency_id")]
        public string CurrencyId { get; set; } = string.Empty;

        [JsonPropertyName("quantity")]
        public int Quantity { get; set; }

        [JsonPropertyName("unit_price")]
        public decimal UnitPrice { get; set; }
    }

    private sealed class MercadoPagoPayerRequest
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("surname")]
        public string Surname { get; set; } = string.Empty;

        [JsonPropertyName("email")]
        public string Email { get; set; } = string.Empty;

        [JsonPropertyName("phone")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public MercadoPagoPhoneRequest? Phone { get; set; }

        [JsonPropertyName("address")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public MercadoPagoAddressRequest? Address { get; set; }
    }

    private sealed class MercadoPagoPhoneRequest
    {
        [JsonPropertyName("area_code")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AreaCode { get; set; }

        [JsonPropertyName("number")]
        public string Number { get; set; } = string.Empty;
    }

    private sealed class MercadoPagoAddressRequest
    {
        [JsonPropertyName("street_name")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? StreetName { get; set; }

        [JsonPropertyName("zip_code")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ZipCode { get; set; }
    }

    private sealed class MercadoPagoPaymentMethodsRequest
    {
        [JsonPropertyName("installments")]
        public int Installments { get; set; }

        [JsonPropertyName("excluded_payment_types")]
        public List<MercadoPagoIdRequest> ExcludedPaymentTypes { get; set; } = [];
    }

    private sealed class MercadoPagoBackUrlsRequest
    {
        [JsonPropertyName("success")]
        public string Success { get; set; } = string.Empty;

        [JsonPropertyName("failure")]
        public string Failure { get; set; } = string.Empty;

        [JsonPropertyName("pending")]
        public string Pending { get; set; } = string.Empty;
    }

    private sealed record MercadoPagoIdRequest([property: JsonPropertyName("id")] string Id);

    private sealed class MercadoPagoPreferenceResponse
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("init_point")]
        public string InitPoint { get; set; } = string.Empty;

        [JsonPropertyName("sandbox_init_point")]
        public string? SandboxInitPoint { get; set; }

        [JsonPropertyName("live_mode")]
        public bool LiveMode { get; set; }
    }
}
