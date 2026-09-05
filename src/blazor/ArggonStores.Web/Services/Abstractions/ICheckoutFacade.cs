using ArggonStores.Shared.CashShift;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Sales;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>Input for a card payment: brick form fields; sale lines are mapped by the facade from the cart.</summary>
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

    /// <summary>MercadoPago card token obtained from the brick.</summary>
    public string Token { get; init; }
    /// <summary>MercadoPago payment method ID (e.g. visa, master).</summary>
    public string PaymentMethodId { get; init; }
    /// <summary>Number of installments selected in the brick.</summary>
    public int Installments { get; init; }
    /// <summary>MercadoPago issuer ID from the brick.</summary>
    public string? IssuerId { get; init; }
    /// <summary>Payer email from the brick.</summary>
    public string? PayerEmail { get; init; }
}

/// <summary>Display data the page supplies for a receipt preview (facade has no IAuthState dependency).</summary>
public record ReceiptPreviewContext
{
    public ReceiptPreviewContext(string cashierName, Guid? storeId)
    {
        CashierName = cashierName;
        StoreId = storeId;
    }

    /// <summary>Display name of the cashier.</summary>
    public string CashierName { get; init; }
    /// <summary>Store identifier for the preview header.</summary>
    public Guid? StoreId { get; init; }
}

/// <summary>Outcome of a checkout sale operation (cash or card). Results, not exceptions.</summary>
public record CheckoutSaleResult
{
    /// <summary>Whether the sale was created successfully.</summary>
    public bool Success { get; init; }
    /// <summary>The created sale mapped for display, if successful.</summary>
    public SaleResponse? Sale { get; init; }
    /// <summary>Human-readable receipt number, when available.</summary>
    public string? ReceiptNumber { get; init; }
    /// <summary>Error message when <see cref="Success"/> is false.</summary>
    public string? ErrorMessage { get; init; }
    /// <summary>The current shift after refreshing (cash sales only).</summary>
    public CashShiftResponse? CurrentShift { get; init; }
}

/// <summary>Outcome of a card payment, including whether the brick submit should be resolved.</summary>
public record CardPaymentResult
{
    /// <summary>Whether the payment and sale were processed successfully.</summary>
    public bool Success { get; init; }
    /// <summary>Whether the MercadoPago brick submit promise should be resolved.</summary>
    public bool ShouldResolveSubmit { get; init; }
    /// <summary>The created sale mapped for display, if successful.</summary>
    public SaleResponse? Sale { get; init; }
    /// <summary>Receipt number of the created sale, when available.</summary>
    public string? ReceiptNumber { get; init; }
    /// <summary>Error message when <see cref="Success"/> is false.</summary>
    public string? ErrorMessage { get; init; }
}

/// <summary>Outcome of a receipt preview request.</summary>
public record ReceiptPreviewResult
{
    /// <summary>Whether the preview was generated successfully.</summary>
    public bool Success { get; init; }
    /// <summary>Preview sale built for display (ReceiptNumber = "PREVIEW").</summary>
    public SaleResponse? Sale { get; init; }
    /// <summary>Raw PDF bytes returned by the API.</summary>
    public byte[]? PdfBytes { get; init; }
    /// <summary>Error message when <see cref="Success"/> is false.</summary>
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Checkout orchestration facade for the POS page: cash sales, card payments,
/// receipt previews, and current-shift retrieval. Keeps sale-line mapping in a
/// single place; cache invalidation and stock broadcast remain in
/// <see cref="ISaleService"/> implementations.
/// </summary>
public interface ICheckoutFacade
{
    /// <summary>Creates a cash sale from the cart, clears the cart, and refreshes the current shift (in that order).</summary>
    Task<CheckoutSaleResult> CompleteCashSaleAsync(decimal cashTendered, string paymentMethod, CancellationToken ct = default);
    /// <summary>Processes a card payment for the current cart contents and reports whether the brick submit should resolve.</summary>
    Task<CardPaymentResult> ProcessCardPaymentAsync(CardPaymentInput input, CancellationToken ct = default);
    /// <summary>Requests a receipt preview for the current cart via the raw receipt-preview API endpoint.</summary>
    Task<ReceiptPreviewResult> GetReceiptPreviewAsync(ReceiptPreviewContext context, CancellationToken ct = default);
    /// <summary>Gets the currently open cash shift.</summary>
    Task<QueryResult<CashShiftResponse>> GetCurrentShiftAsync(CancellationToken ct = default);
}
