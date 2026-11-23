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
    private readonly PaymentRetryPolicy _retryPolicy;
    private readonly TimeProvider _timeProvider;

    public PaymentService(
        IPaymentTransactionRepository paymentTransactionRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IMercadoPagoGateway mercadoPagoGateway,
        PaymentRetryPolicy? retryPolicy = null,
        TimeProvider? timeProvider = null)
    {
        _paymentTransactionRepository = paymentTransactionRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _mercadoPagoGateway = mercadoPagoGateway;
        _retryPolicy = retryPolicy ?? PaymentRetryPolicy.Default;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public string GetPublicKey() => _mercadoPagoGateway.GetPublicKey();

    public async Task<PaymentTransaction?> GetTransactionByOrderIdAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _paymentTransactionRepository.GetByOrderIdAsync(orderId, storeId, cancellationToken);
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

        var storeId = order.StoreId;




        if (order.PaymentMethod == PaymentMethod.Cash)
        {
            throw new DomainValidationException("Esta orden se paga en efectivo al retirar.");
        }






        EnsureRetryable(order);

        var rows = await _paymentTransactionRepository.ListByOrderIdAsync(orderId, storeId, cancellationToken);

        if (rows.Any(t => t.Status == PaymentStatus.Paid))
        {


            throw new DomainValidationException("Este pedido ya fue pagado.");
        }



        if (rows.Any(IsInReview))
        {
            throw new DomainValidationException(PaymentRetryPolicy.InReviewMessage);
        }



        var unboundExisting = rows.FirstOrDefault(IsUnbound);
        if (unboundExisting is not null
            && !string.IsNullOrWhiteSpace(unboundExisting.ProviderReference)
            && _timeProvider.GetUtcNow() <= _retryPolicy.DeadlineFor(order.CreatedAt))
        {
            var reused = await _mercadoPagoGateway.GetPreferenceAsync(
                storeId, unboundExisting.ProviderReference!, cancellationToken);
            if (reused is not null && !string.IsNullOrWhiteSpace(reused.InitPoint))
            {
                return (reused.InitPoint, reused.PreferenceId);
            }
        }

        var items = order.Items.Select(item =>
        {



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
            AccountReturnOrderId = accountReturnOrderId,



            ExpiresAt = _retryPolicy.DeadlineFor(order.CreatedAt)
        }, cancellationToken);







        var unbound = rows.FirstOrDefault(IsUnbound);
        if (unbound is not null)
        {
            unbound.SetProviderReference(result.PreferenceId);
        }
        else
        {
            await _paymentTransactionRepository.AddAsync(new PaymentTransaction(
                Guid.NewGuid(),
                storeId,
                orderId,
                "MercadoPago",
                order.Total,
                PaymentStatus.Pending,
                _timeProvider.GetUtcNow().UtcDateTime,
                providerReference: result.PreferenceId), cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return (result.InitPoint, result.PreferenceId);
    }

    public async Task<bool> HasPaymentInReviewAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
    {
        var rows = await _paymentTransactionRepository.ListByOrderIdAsync(orderId, storeId, cancellationToken);
        return rows.Any(IsInReview);
    }






    private static bool IsInReview(PaymentTransaction t) =>
        t.ProviderPaymentId is not null
        && t.Status == PaymentStatus.Pending
        && string.Equals(t.ProviderStatus, "in_process", StringComparison.OrdinalIgnoreCase);



    private static bool IsUnbound(PaymentTransaction t) =>
        t.ProviderPaymentId is null && !long.TryParse(t.ProviderReference, out _);

    private void EnsureRetryable(EcommerceOrder order)
    {
        if (order.Status == EcommerceOrderStatus.PendingPayment)
        {
            return;
        }

        if (order.Status is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled || order.PaymentStatus == PaymentStatus.Paid)
        {
            throw new DomainValidationException("Este pedido ya fue pagado.");
        }

        if (order.Status == EcommerceOrderStatus.Failed && order.PaymentStatus == PaymentStatus.Failed)
        {
            if (_timeProvider.GetUtcNow() > _retryPolicy.DeadlineFor(order.CreatedAt))
            {
                throw new DomainValidationException(PaymentRetryPolicy.ExpiredMessage);
            }

            return;
        }

        throw new DomainValidationException("Este pedido ya no se puede pagar en línea.");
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
