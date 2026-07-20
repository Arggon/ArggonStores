using ArggonStores.Shared;

namespace ArggonStores.Web.Models;

public class PaymentSubmitResult
{
    public string SelectedPaymentMethod { get; set; } = "card";
    public System.Text.Json.JsonElement? FormData { get; set; }
    public bool Success { get; set; }
}
