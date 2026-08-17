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

    public async Task<PaymentTransaction?> GetTransactionByOrderIdAsync(Guid orderId)
    {
        return await _paymentTransactionRepository.GetByOrderIdAsync(orderId);
    }

    public async Task<(string InitPoint, string PreferenceId)> CreatePaymentPreferenceAsync(
        Guid orderId,
        EcommerceOrder order,
        string? storefrontBaseUrl = null)
    {
        var existingTransaction = await _paymentTransactionRepository.GetByOrderIdAsync(orderId);

        if (existingTransaction?.Status == PaymentStatus.Paid)
        {
            throw new DomainValidationException("Cannot create payment preference for a paid order.");
        }

        var items = order.Items.Select(item => new MercadoPagoPreferenceItem
        {
            ExternalId = item.Barcode ?? item.ProductId.ToString(),
            Title = item.ProductName,
            Description = $"Ref: {orderId}",
            UnitPrice = item.UnitPrice,
            Quantity = (int)item.Quantity
        }).ToList();

        var result = await _mercadoPagoGateway.CreatePreferenceAsync(new MercadoPagoPreferenceRequest
        {
            ExternalReference = orderId.ToString(),
            Items = items
        });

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
            await _paymentTransactionRepository.AddAsync(transaction);
        }

        await _unitOfWork.SaveChangesAsync();

        return (result.InitPoint, result.PreferenceId);
    }

    public async Task<(string InitPoint, string PreferenceId)> CreatePosPaymentPreferenceAsync(
        decimal amount,
        string externalReference,
        Guid userId)
    {
        if (amount <= 0)
        {
            throw new DomainValidationException("Amount must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(externalReference))
        {
            externalReference = Guid.NewGuid().ToString();
        }

        var user = await _userRepository.GetByIdAsync(userId);
        var (firstName, surname) = SplitFullName(user?.FullName);

        var result = await _mercadoPagoGateway.CreatePreferenceAsync(new MercadoPagoPreferenceRequest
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
        });

        return (result.InitPoint, result.PreferenceId);
    }

    public async Task<(bool Success, long? PaymentId, string? StatusDetail, string? ErrorMessage)> ProcessCardPaymentAsync(
        string token,
        string paymentMethodId,
        int installments,
        string? issuerId,
        string? payerEmail,
        decimal amount,
        string externalReference)
    {
        var result = await _mercadoPagoGateway.ProcessCardPaymentAsync(new MercadoPagoCardPaymentRequest
        {
            Token = token,
            PaymentMethodId = paymentMethodId,
            Installments = installments,
            IssuerId = issuerId,
            PayerEmail = payerEmail,
            Amount = amount,
            ExternalReference = externalReference
        });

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
