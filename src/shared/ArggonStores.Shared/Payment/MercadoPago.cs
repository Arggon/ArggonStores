using System.ComponentModel.DataAnnotations;

namespace ArggonStores.Shared.Payment;

/// <summary>Mercado Pago configuration values exposed to the frontend.</summary>
public record MercadoPagoConfig
{
    /// <summary>Whether the Mercado Pago payment provider is enabled.</summary>
    public bool Enabled { get; init; }
    /// <summary>Public key for initializing the Mercado Pago checkout.</summary>
    public string PublicKey { get; init; } = string.Empty;
}

/// <summary>Request payload for creating a Mercado Pago payment preference.</summary>
public record PaymentPreferenceRequest
{
    /// <summary>Total amount to be charged.</summary>
    [Range(0.01, 99999999.99)]
    public decimal Amount { get; init; }
    /// <summary>Optional external reference for order matching.</summary>
    public string? ExternalReference { get; init; }
}

/// <summary>Response containing Mercado Pago checkout details.</summary>
public record PaymentPreferenceResponse
{
    /// <summary>URL to redirect the customer to the Mercado Pago checkout page.</summary>
    public string InitPoint { get; init; } = string.Empty;
    /// <summary>Mercado Pago preference identifier.</summary>
    public string PreferenceId { get; init; } = string.Empty;
    /// <summary>Public key for embedding the checkout in the frontend.</summary>
    public string PublicKey { get; init; } = string.Empty;
}
