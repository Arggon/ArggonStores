using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public class EcommerceOrder : ITenantScoped
{
    public EcommerceOrder()
    {
    }

    internal EcommerceOrder(Guid storeId, EcommerceOrderStatus status)
    {
        StoreId = storeId;
        Status = status;
        PaymentStatus = status == EcommerceOrderStatus.Paid ? PaymentStatus.Paid : PaymentStatus.Pending;
    }

    public EcommerceOrder(
        Guid id,
        Guid storeId,
        Guid sourceCartId,


        string? orderToken,
        string customerName,
        string customerEmail,
        string? customerPhone,
        FulfillmentMethod fulfillmentMethod,
        string? shippingAddressLine1,
        string? shippingAddressLine2,
        string? city,
        string? stateOrProvince,
        string? postalCode,
        string? notes,
        decimal subTotal,
        decimal taxTotal,
        decimal total,
        DateTime createdAt,
        EcommerceOrderStatus status = EcommerceOrderStatus.PendingPayment,
        PaymentStatus paymentStatus = PaymentStatus.Pending,
        DateTime? paidAt = null,
        DateTime? updatedAt = null,
        PaymentMethod paymentMethod = PaymentMethod.Card)
    {
        Id = id;
        StoreId = storeId;
        SourceCartId = sourceCartId;
        OrderToken = orderToken;
        CustomerName = customerName;
        CustomerEmail = customerEmail;
        CustomerPhone = customerPhone;
        FulfillmentMethod = fulfillmentMethod;
        ShippingAddressLine1 = shippingAddressLine1;
        ShippingAddressLine2 = shippingAddressLine2;
        City = city;
        StateOrProvince = stateOrProvince;
        PostalCode = postalCode;
        Notes = notes;
        SubTotal = subTotal;
        TaxTotal = taxTotal;
        Total = total;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt ?? createdAt;
        Status = status;
        PaymentStatus = paymentStatus;
        PaidAt = paidAt;
        PaymentMethod = paymentMethod;
    }

    public Guid Id { get; private set; }






    public Guid StoreId { get; private set; }
    public Guid SourceCartId { get; private set; }
    public string CustomerName { get; private set; } = string.Empty;
    public string CustomerEmail { get; private set; } = string.Empty;
    public string? CustomerPhone { get; private set; }
    public FulfillmentMethod FulfillmentMethod { get; private set; }







    public PaymentMethod PaymentMethod { get; private set; } = PaymentMethod.Card;
    public string? ShippingAddressLine1 { get; private set; }
    public string? ShippingAddressLine2 { get; private set; }
    public string? City { get; private set; }
    public string? StateOrProvince { get; private set; }
    public string? PostalCode { get; private set; }
    public string? Notes { get; private set; }
    public string? OrderToken { get; private set; }
    public decimal SubTotal { get; private set; }
    public decimal TaxTotal { get; private set; }
    public decimal Total { get; private set; }
    public EcommerceOrderStatus Status { get; private set; }
    public PaymentStatus PaymentStatus { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? PaidAt { get; private set; }
    public string? ProcessedBy { get; private set; }
    public Guid? CustomerId { get; private set; }
    public Customer? Customer { get; set; }
    public ICollection<EcommerceOrderItem> Items { get; set; } = [];
    public ICollection<PaymentTransaction> PaymentTransactions { get; set; } = [];










    public bool StockReserved { get; private set; }





    public OrderAttentionReason AttentionReason { get; private set; }
    public DateTime? AttentionRaisedAt { get; private set; }
    public DateTime? AttentionResolvedAt { get; private set; }
    public Guid? AttentionResolvedBy { get; private set; }





    public DateTime? StockRestoredAt { get; private set; }






    public bool RaiseAttention(OrderAttentionReason reason, DateTime now)
    {
        if (reason == OrderAttentionReason.None)
        {
            throw new DomainValidationException("An attention reason is required.");
        }

        var active = AttentionReason != OrderAttentionReason.None && AttentionResolvedAt is null;
        if (active && reason.Severity() <= AttentionReason.Severity())
        {
            return false;
        }

        AttentionReason = reason;
        AttentionRaisedAt = now;
        AttentionResolvedAt = null;
        AttentionResolvedBy = null;
        UpdatedAt = now;
        return true;
    }


    public bool NeedsAttention => AttentionReason != OrderAttentionReason.None && AttentionResolvedAt is null;





    public bool ResolveAttention(Guid resolvedBy, DateTime now)
    {
        if (!NeedsAttention)
        {
            return false;
        }

        AttentionResolvedAt = now;
        AttentionResolvedBy = resolvedBy;
        UpdatedAt = now;
        return true;
    }






    public bool AutoResolveAttention(OrderAttentionReason expected, DateTime now)
    {
        if (!NeedsAttention || AttentionReason != expected)
        {
            return false;
        }

        AttentionResolvedAt = now;
        AttentionResolvedBy = null;
        UpdatedAt = now;
        return true;
    }

    public void MarkStockReserved()
    {
        StockReserved = true;
    }

    public void TransitionTo(EcommerceOrderStatus newStatus)
    {
        if (!IsValidOrderStatusTransition(Status, newStatus))
        {
            throw new InvalidStatusException($"Invalid status transition from {Status} to {newStatus}");
        }

        if (newStatus == EcommerceOrderStatus.Paid && Status != EcommerceOrderStatus.Paid)
        {
            PaymentStatus = PaymentStatus.Paid;
            PaidAt = DateTime.UtcNow;
        }

        if (newStatus == EcommerceOrderStatus.Cancelled
            && (Status == EcommerceOrderStatus.Paid || Status == EcommerceOrderStatus.Fulfilled))
        {
            PaymentStatus = PaymentStatus.Refunded;
        }

        Status = newStatus;
        UpdatedAt = DateTime.UtcNow;
    }

    public void ApplyPaymentStatus(PaymentStatus paymentStatus, DateTime? completedAt = null, string? providerReference = null, string? providerInitPoint = null)
    {
        if (Status is EcommerceOrderStatus.Cancelled or EcommerceOrderStatus.Fulfilled)
        {
            throw new DomainValidationException("Cannot update payment status for an order that is already cancelled or fulfilled");
        }

        if (Status == EcommerceOrderStatus.Paid && paymentStatus != PaymentStatus.Paid)
        {
            throw new DomainValidationException("Paid orders cannot be moved to a non-paid payment status.");
        }

        if (paymentStatus == PaymentStatus.Paid)
        {
            var wasPaid = Status == EcommerceOrderStatus.Paid;
            if (!wasPaid)
            {
                Status = EcommerceOrderStatus.Paid;
                PaymentStatus = PaymentStatus.Paid;
                PaidAt = completedAt ?? DateTime.UtcNow;
            }

            UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            var mapped = MapOrderStatus(paymentStatus);
            PaymentStatus = paymentStatus;
            Status = mapped;
            UpdatedAt = DateTime.UtcNow;
        }
    }






    public bool MarkRefunded(DateTime now)
    {
        if (Status == EcommerceOrderStatus.Refunded)
        {
            return false;
        }

        if (Status != EcommerceOrderStatus.Paid)
        {
            throw new DomainValidationException($"Only paid orders can be marked as refunded (order is {Status}).");
        }

        Status = EcommerceOrderStatus.Refunded;
        PaymentStatus = PaymentStatus.Refunded;
        UpdatedAt = now;
        return true;
    }

    public void SetProcessedBy(string? processedBy)
    {
        ProcessedBy = processedBy;
    }

    public void SetCustomer(Guid customerId)
    {
        if (customerId == Guid.Empty)
        {
            throw new DomainValidationException("Customer id must not be empty.");
        }

        CustomerId = customerId;
    }

    private static bool IsValidOrderStatusTransition(EcommerceOrderStatus currentStatus, EcommerceOrderStatus newStatus)
    {
        if (currentStatus == newStatus)
        {
            return true;
        }

        return currentStatus switch
        {
            EcommerceOrderStatus.PendingPayment => newStatus is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Cancelled,
            EcommerceOrderStatus.Paid => newStatus is EcommerceOrderStatus.Fulfilled or EcommerceOrderStatus.Cancelled,
            EcommerceOrderStatus.Fulfilled => newStatus == EcommerceOrderStatus.Cancelled,
            EcommerceOrderStatus.Cancelled => false,
            _ => false
        };
    }

    private static EcommerceOrderStatus MapOrderStatus(PaymentStatus paymentStatus)
    {
        return paymentStatus switch
        {
            PaymentStatus.Paid => EcommerceOrderStatus.Paid,
            PaymentStatus.Failed => EcommerceOrderStatus.Failed,
            PaymentStatus.Pending => EcommerceOrderStatus.PendingPayment,
            _ => throw new InvalidStatusException("Unsupported payment status value.")
        };
    }





    public void AnonymizeCustomerData()
    {
        CustomerId = null;
        CustomerName = "Cliente eliminado";
        CustomerEmail = $"deleted-{Id:N}@deleted.arggonstores.invalid";
        CustomerPhone = null;
        ShippingAddressLine1 = null;
        ShippingAddressLine2 = null;
        City = null;
        StateOrProvince = null;
        PostalCode = null;
        Notes = null;
        OrderToken = null;
        UpdatedAt = DateTime.UtcNow;
    }
}

public class EcommerceOrderItem
{
    public EcommerceOrderItem()
    {
    }

    public EcommerceOrderItem(
        Guid id,
        Guid productId,
        string productName,
        string barcode,
        decimal unitPrice,
        decimal quantity,
        decimal taxRate,
        decimal lineSubTotal,
        decimal lineTaxTotal,
        decimal lineTotal)
    {
        if (quantity <= 0)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        Id = id;
        ProductId = productId;
        ProductName = productName;
        Barcode = barcode;
        UnitPrice = unitPrice;
        Quantity = quantity;
        TaxRate = taxRate;
        LineSubTotal = lineSubTotal;
        LineTaxTotal = lineTaxTotal;
        LineTotal = lineTotal;
    }

    public Guid Id { get; private set; }
    public Guid EcommerceOrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public string Barcode { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal TaxRate { get; private set; }
    public decimal LineSubTotal { get; private set; }
    public decimal LineTaxTotal { get; private set; }
    public decimal LineTotal { get; private set; }






    public decimal QuantityRestored { get; private set; }


    public decimal RemainingRestorable => Quantity - QuantityRestored;

    public EcommerceOrder Order { get; set; } = null!;





    public bool TryRecordRestoredQuantity(decimal quantity)
    {
        if (quantity <= 0m || quantity > RemainingRestorable)
        {
            return false;
        }

        QuantityRestored += quantity;
        return true;
    }


    public void MarkFullyRestored()
    {
        QuantityRestored = Quantity;
    }
}

public class PaymentTransaction : ITenantScoped
{
    public PaymentTransaction()
    {
    }

    public PaymentTransaction(
        Guid id,
        Guid storeId,
        Guid ecommerceOrderId,
        string provider,
        decimal amount,
        PaymentStatus status,
        DateTime createdAt,
        string? providerReference = null,
        string? providerInitPoint = null,
        DateTime? completedAt = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("Store id is required.");
        Id = id;
        StoreId = storeId;
        EcommerceOrderId = ecommerceOrderId;
        Provider = provider;
        Amount = amount;
        Status = status;
        CreatedAt = createdAt;
        ProviderReference = providerReference;
        ProviderInitPoint = providerInitPoint;
        CompletedAt = completedAt;
    }





    public PaymentTransaction(
        Guid id,
        Guid storeId,
        string provider,
        decimal amount,
        PaymentStatus status,
        DateTime createdAt,
        string? providerReference = null,
        string? providerInitPoint = null,
        DateTime? completedAt = null)
        : this(id, storeId, default, provider, amount, status, createdAt, providerReference, providerInitPoint, completedAt)
    {
    }

    public Guid Id { get; private set; }


    public Guid StoreId { get; private set; }

    public Guid EcommerceOrderId { get; private set; }
    public string Provider { get; private set; } = string.Empty;




    public string? ProviderReference { get; private set; }


    public string? ProviderPaymentId { get; private set; }
    public string? ProviderStatus { get; private set; }
    public DateTime? ProviderStatusAt { get; private set; }
    public decimal? RefundedAmount { get; private set; }






    public const string ProviderPaymentIdUniqueIndexName = "UX_PaymentTransactions_Provider_ProviderPaymentId";


    public const string OrderStoreMatchForeignKeyName = "FK_PaymentTransactions_EcommerceOrders_Id_StoreId";


    public const string EcommerceOrdersIdStoreIdUniqueIndexName = "UQ_EcommerceOrders_Id_StoreId";
    public string? ProviderInitPoint { get; private set; }
    public decimal Amount { get; private set; }
    public PaymentStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    public EcommerceOrder Order { get; set; } = null!;

    public void UpdatePaymentStatus(PaymentStatus status, string? providerReference, DateTime? completedAt)
    {
        Status = status;
        ProviderReference = string.IsNullOrWhiteSpace(providerReference) ? ProviderReference : providerReference.Trim();
        CompletedAt = status == PaymentStatus.Pending ? null : completedAt;
    }






    public void RecordProviderPayment(string providerPaymentId, PaymentStatus status, string? providerStatus, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(providerPaymentId))
        {
            throw new DomainValidationException("Provider payment id is required.");
        }

        var id = providerPaymentId.Trim();
        if (ProviderPaymentId is not null && ProviderPaymentId != id)
        {
            throw new DomainValidationException("A payment transaction cannot change its provider payment id.");
        }

        ProviderPaymentId = id;
        Status = status;
        ProviderStatus = string.IsNullOrWhiteSpace(providerStatus) ? status.ToString() : providerStatus.Trim();
        ProviderStatusAt = now;
        CompletedAt = status == PaymentStatus.Pending ? null : now;
    }





    public void RecordRefundedAmount(decimal refundedAmount)
    {
        RefundedAmount = Math.Clamp(refundedAmount, 0m, Amount);
    }

    public void SetProviderReference(string providerReference)
    {
        ProviderReference = providerReference;
    }
}
