namespace ArggonStores.Web.Models;

public class PaymentSubmitResult
{
    public string SelectedPaymentMethod { get; set; } = "card";
    public object? FormData { get; set; }
    public bool Success { get; set; }
}