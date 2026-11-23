using ArggonStores.Shared.CashShift;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Sales;

namespace ArggonStores.Web.Services.Abstractions;


public record CardPaymentInput
{
    public CardPaymentInput(string token, string paymentMethodId, int installments, string? issuerId, string? payerEmail)
    {
        Token = token;
        PaymentMethodId = paymentMethodId;
        Installments = installments;
        IssuerId = issuerId;
        PayerEmail = payerEmail;
    }


    public string Token { get; init; }

    public string PaymentMethodId { get; init; }

    public int Installments { get; init; }

    public string? IssuerId { get; init; }

    public string? PayerEmail { get; init; }
}


public record ReceiptPreviewContext
{
    public ReceiptPreviewContext(string cashierName, Guid? storeId)
    {
        CashierName = cashierName;
        StoreId = storeId;
    }


    public string CashierName { get; init; }

    public Guid? StoreId { get; init; }
}


public record CheckoutSaleResult
{

    public bool Success { get; init; }

    public SaleResponse? Sale { get; init; }

    public string? ReceiptNumber { get; init; }

    public string? ErrorMessage { get; init; }

    public CashShiftResponse? CurrentShift { get; init; }
}


public record CardPaymentResult
{

    public bool Success { get; init; }

    public bool ShouldResolveSubmit { get; init; }

    public SaleResponse? Sale { get; init; }

    public string? ReceiptNumber { get; init; }

    public string? ErrorMessage { get; init; }
}


public record ReceiptPreviewResult
{

    public bool Success { get; init; }

    public SaleResponse? Sale { get; init; }

    public byte[]? PdfBytes { get; init; }

    public string? ErrorMessage { get; init; }
}







public interface ICheckoutFacade
{

    Task<CheckoutSaleResult> CompleteCashSaleAsync(decimal cashTendered, string paymentMethod, CancellationToken ct = default);

    Task<CardPaymentResult> ProcessCardPaymentAsync(CardPaymentInput input, CancellationToken ct = default);

    Task<ReceiptPreviewResult> GetReceiptPreviewAsync(ReceiptPreviewContext context, CancellationToken ct = default);

    Task<QueryResult<CashShiftResponse>> GetCurrentShiftAsync(CancellationToken ct = default);
}
