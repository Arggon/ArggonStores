namespace ArggonStores.Web.Models;

public class MercadoPagoConfig
{
    public string PublicKey { get; set; } = string.Empty;
}

public class PaymentPreferenceResponse
{
    public string InitPoint { get; set; } = string.Empty;
    public string PreferenceId { get; set; } = string.Empty;
    public string PublicKey { get; set; } = string.Empty;
}

public class PaymentPreferenceRequest
{
    public decimal Amount { get; set; }
    public string? ExternalReference { get; set; }
}

public enum PaymentMethodType
{
    Cash,
    Card
}