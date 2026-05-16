namespace ArggonStores.Application.DTOs;

public class PosPaymentPreferenceRequest
{
    public decimal Amount { get; set; }
    public string? ExternalReference { get; set; }
}

public class PosPaymentPreferenceResponse
{
    public string InitPoint { get; set; } = string.Empty;
    public string PreferenceId { get; set; } = string.Empty;
    public string PublicKey { get; set; } = string.Empty;
}

public class MercadoPagoConfigResponse
{
    public string PublicKey { get; set; } = string.Empty;
}