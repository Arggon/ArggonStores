using System.ComponentModel.DataAnnotations;

namespace ArggonStores.Shared.Payment;


public record MercadoPagoConfig
{

    public bool Enabled { get; init; }

    public string PublicKey { get; init; } = string.Empty;
}


public record PaymentPreferenceRequest
{

    [Range(0.01, 99999999.99)]
    public decimal Amount { get; init; }

    public string? ExternalReference { get; init; }
}


public record PaymentPreferenceResponse
{

    public string InitPoint { get; init; } = string.Empty;

    public string PreferenceId { get; init; } = string.Empty;

    public string PublicKey { get; init; } = string.Empty;
}
