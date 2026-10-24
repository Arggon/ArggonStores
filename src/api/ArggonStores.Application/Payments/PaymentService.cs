using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Application.Payments;

public class PaymentService : IPaymentService
{
    private readonly IPaymentTransactionRepository _paymentTransactionRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMercadoPagoGateway _mercadoPagoGateway;

    public PaymentService(
        IPaymentTransactionRepository paymentTransactionRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IMercadoPagoGateway mercadoPagoGateway)
    {
        _paymentTransactionRepository = paymentTransactionRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _mercadoPagoGateway = mercadoPagoGateway;
    }

    public string GetPublicKey() => _mercadoPagoGateway.GetPublicKey();

    public async Task<PaymentTransaction?> GetTransactionByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _paymentTransactionRepository.GetByOrderIdAsync(orderId, cancellationToken);
    }

    public async Task<(string InitPoint, string PreferenceId)> CreatePaymentPreferenceAsync(
        Guid orderId,
        EcommerceOrder order,
        string? storeSubdomain = null,
        CancellationToken cancellationToken = default)
    {
        var storefrontReturn = string.IsNullOrWhiteSpace(storeSubdomain)
            ? null
            : new MercadoPagoStorefrontReturn(storeSubdomain, orderId);
        return await CreateOrderPreferenceAsync(orderId, order, storefrontReturn, accountReturnOrderId: null, cancellationToken);
    }

    public Task<(string InitPoint, string PreferenceId)> CreateAccountPaymentPreferenceAsync(
        Guid orderId,
        EcommerceOrder order,
        CancellationToken cancellationToken = default)
        => CreateOrderPreferenceAsync(orderId, order, storefrontReturn: null, accountReturnOrderId: orderId, cancellationToken);

    private async Task<(string InitPoint, string PreferenceId)> CreateOrderPreferenceAsync(
        Guid orderId,
        EcommerceOrder order,
        MercadoPagoStorefrontReturn? storefrontReturn,
        Guid? accountReturnOrderId,
        CancellationToken cancellationToken)
    {
        // Order StoreId is required (orders are store-scoped at creation).
        var storeId = order.StoreId;

        // task-pickup-cash-payment: cash orders are collected at the store counter
        // through the POS — they are created with NO MercadoPago transaction, so no
        // preference can exist for them. Refuse before any gateway call.
        if (order.PaymentMethod == PaymentMethod.Cash)
        {
            throw new DomainValidationException("Esta orden se paga en efectivo al retirar.");
        }

        var existingTransaction = await _paymentTransactionRepository.GetByOrderIdAsync(orderId, cancellationToken);

        if (existingTransaction?.Status == PaymentStatus.Paid)
        {
            // User-facing: this message travels to shoppers through the account
            // pay-now endpoint, so it stays in Spanish like the cash copy above.
            throw new DomainValidationException("Este pedido ya fue pagado.");
        }

        var items = order.Items.Select(item =>
        {
            // MercadoPago only accepts integer quantities >= 1. Fractional (weight-based)
            // lines are sent as quantity 1 with the line total as unit price so the
            // charged amount matches the order total.
            var isFractional = item.Quantity != Math.Floor(item.Quantity);
            return new MercadoPagoPreferenceItem
            {
                ExternalId = item.Barcode ?? item.ProductId.ToString(),
                Title = item.ProductName,
                Description = $"Ref: {orderId}",
                UnitPrice = isFractional ? item.UnitPrice * item.Quantity : item.UnitPrice,
                Quantity = isFractional ? 1 : (int)item.Quantity
            };
        }).ToList();

        var result = await _mercadoPagoGateway.CreatePreferenceAsync(storeId, new MercadoPagoPreferenceRequest
        {
            ExternalReference = orderId.ToString(),
            Items = items,
            StorefrontReturn = storefrontReturn,
            AccountReturnOrderId = accountReturnOrderId
        }, cancellationToken);

        var transaction = existingTransaction ?? new PaymentTransaction(
            Guid.NewGuid(),
            orderId,
            "MercadoPago",
            order.Total,
            PaymentStatus.Pending,
            DateTime.UtcNow,
            providerReference: result.PreferenceId);

        if (existingTransaction is not null)
        {
            transaction.SetProviderReference(result.PreferenceId);
        }

        if (existingTransaction is null)
        {
            await _paymentTransactionRepository.AddAsync(transaction, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return (result.InitPoint, result.PreferenceId);
    }

    public async Task<(string InitPoint, string PreferenceId)> CreatePosPaymentPreferenceAsync(
        Guid storeId,
        decimal amount,
        string externalReference,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (amount <= 0)
        {
            throw new DomainValidationException("Amount must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(externalReference))
        {
            externalReference = Guid.NewGuid().ToString();
        }

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        var (firstName, surname) = SplitFullName(user?.FullName);

        var result = await _mercadoPagoGateway.CreatePreferenceAsync(storeId, new MercadoPagoPreferenceRequest
        {
            ExternalReference = externalReference,
            Items =
            [
                new MercadoPagoPreferenceItem
                {
                    ExternalId = "pos-sale",
                    Title = "Venta POS ArggonStores",
                    Description = $"Venta en punto de venta - Ref: {externalReference}",
                    Quantity = 1,
                    UnitPrice = amount
                }
            ],
            PayerFirstName = firstName,
            PayerSurname = surname
        }, cancellationToken);

        return (result.InitPoint, result.PreferenceId);
    }

    public async Task<(bool Success, long? PaymentId, string? StatusDetail, string? ErrorMessage)> ProcessCardPaymentAsync(
        Guid storeId,
        string token,
        string paymentMethodId,
        int installments,
        string? issuerId,
        string? payerEmail,
        decimal amount,
        string externalReference,
        CancellationToken cancellationToken = default)
    {
        var result = await _mercadoPagoGateway.ProcessCardPaymentAsync(storeId, new MercadoPagoCardPaymentRequest
        {
            Token = token,
            PaymentMethodId = paymentMethodId,
            Installments = installments,
            IssuerId = issuerId,
            PayerEmail = payerEmail,
            Amount = amount,
            ExternalReference = externalReference
        }, cancellationToken);

        return (result.Success, result.PaymentId, result.StatusDetail, result.ErrorMessage);
    }

    private static (string FirstName, string Surname) SplitFullName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return ("Cliente", "POS");
        }

        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return ("Cliente", "POS");
        }

        if (parts.Length == 1)
        {
            return (parts[0], "POS");
        }

        return (parts[0], string.Join(' ', parts.Skip(1)));
    }
}
