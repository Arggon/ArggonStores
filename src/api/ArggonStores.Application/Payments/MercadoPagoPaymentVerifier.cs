using ArggonStores.Application.Orders;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Payments;

public sealed class MercadoPagoPaymentVerifier : IMercadoPagoPaymentVerifier
{
    private readonly IStoreMercadoPagoResolver _storeMercadoPagoResolver;
    private readonly string _expectedCurrency;

    public MercadoPagoPaymentVerifier(
        IStoreMercadoPagoResolver storeMercadoPagoResolver,
        IOptions<PosSettings> posSettings)
    {
        _storeMercadoPagoResolver = storeMercadoPagoResolver;
        var code = posSettings.Value.CurrencyCode;
        _expectedCurrency = string.IsNullOrWhiteSpace(code)
            ? PosSettings.DefaultCurrencyCode
            : code.Trim().ToUpperInvariant();
    }

    public async Task<string?> VerifyAgainstStoreAsync(
        Guid storeId,
        MercadoPagoPaymentDetails payment,
        string expectedPaymentId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(payment.Id))
        {
            return "MercadoPago returned a payment without an id.";
        }

        if (!string.Equals(payment.Id.Trim(), expectedPaymentId.Trim(), StringComparison.Ordinal))
        {
            return $"payment id '{payment.Id}' does not match notified id '{expectedPaymentId}'.";
        }

        var credentials = await _storeMercadoPagoResolver.ResolveAsync(storeId, cancellationToken);
        var expectedAccounts = new[] { credentials?.CollectorId, credentials?.UserId }
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!.Trim())
            .ToArray();
        if (expectedAccounts.Length == 0)
        {
            return "store has no MercadoPago collector/user id to verify the payment receiver.";
        }

        if (string.IsNullOrWhiteSpace(payment.CollectorId)
            || !expectedAccounts.Contains(payment.CollectorId.Trim(), StringComparer.Ordinal))
        {
            return $"payment collector '{payment.CollectorId}' is not the store's MercadoPago account.";
        }

        if (!string.Equals(payment.CurrencyId?.Trim(), _expectedCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return $"payment currency '{payment.CurrencyId}' is not '{_expectedCurrency}'.";
        }

        return null;
    }

    public string? VerifyAgainstOrder(Guid storeId, MercadoPagoPaymentDetails payment, EcommerceOrder order)
    {
        if (order.StoreId != storeId)
        {
            return $"order belongs to another store ({order.StoreId}).";
        }

        return AmountDoesNotEqual(payment, order.Total, "order total");
    }

    public string? VerifyAgainstSale(Guid storeId, MercadoPagoPaymentDetails payment, Sale sale)
    {
        if (sale.StoreId != storeId)
        {
            return $"sale belongs to another store ({sale.StoreId}).";
        }

        return AmountDoesNotEqual(payment, sale.Total, "sale total");
    }

    private string? AmountDoesNotEqual(MercadoPagoPaymentDetails payment, decimal expected, string expectedName)
    {
        if (payment.TransactionAmount is { } amount && RoundMoney(amount) == RoundMoney(expected))
        {
            return null;
        }

        return $"payment amount {payment.TransactionAmount?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "(none)"} does not equal {expectedName} {expected.ToString(System.Globalization.CultureInfo.InvariantCulture)}.";
    }

    public bool TryMapPaymentStatus(string? mercadoPagoStatus, out PaymentStatus paymentStatus)
    {
        switch (mercadoPagoStatus?.Trim().ToLowerInvariant())
        {
            case "approved":
                paymentStatus = PaymentStatus.Paid;
                return true;
            case "rejected":
            case "cancelled":
                paymentStatus = PaymentStatus.Failed;
                return true;
            case "refunded":
            case "charged_back":
                paymentStatus = PaymentStatus.Refunded;
                return true;
            case "pending":
            case "in_process":
            case "in_mediation":
                paymentStatus = PaymentStatus.Pending;
                return true;
            default:
                paymentStatus = default;
                return false;
        }
    }

    public PaymentReversal? ClassifyReversal(MercadoPagoPaymentDetails payment, EcommerceOrder order)
    {
        var orderWasPaid = order.Status is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled or EcommerceOrderStatus.Refunded;

        return ClassifyReversal(payment, orderWasPaid);
    }

    public PaymentReversal? ClassifyReversal(MercadoPagoPaymentDetails payment, Sale sale) =>
        ClassifyReversal(payment, sale.Status == SaleStatus.Completed);

    private static PaymentReversal? ClassifyReversal(MercadoPagoPaymentDetails payment, bool wasPaid)
    {
        var status = payment.Status?.Trim().ToLowerInvariant();

        return status switch
        {
            "refunded" => PaymentReversal.Refunded,
            "charged_back" => PaymentReversal.ChargedBack,
            "in_mediation" when wasPaid => PaymentReversal.InMediation,
            "approved" when wasPaid && payment.TransactionAmountRefunded > 0m => PaymentReversal.PartialRefund,
            _ => null
        };
    }

    public decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
