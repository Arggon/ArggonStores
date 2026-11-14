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
        // Nullable to match the OrderToken property: guest orders are claimed later, so
        // the ctor legitimately accepts a null token.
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

    /// <summary>
    /// Store the order belongs to. Required: orders are only created through
    /// checkout against a subdomain-resolved active store, and every payment,
    /// receipt, sale and stock flow is store-scoped.
    /// </summary>
    public Guid StoreId { get; private set; }
    public Guid SourceCartId { get; private set; }
    public string CustomerName { get; private set; } = string.Empty;
    public string CustomerEmail { get; private set; } = string.Empty;
    public string? CustomerPhone { get; private set; }
    public FulfillmentMethod FulfillmentMethod { get; private set; }
    /// <summary>
    /// How the customer chose to pay (task-pickup-cash-payment): Card is the
    /// MercadoPago online flow, Cash is collected at the store counter from the
    /// POS (Cash is valid for Pickup orders only and carries no MercadoPago
    /// transaction). Defaults to Card so legacy construction paths (and the DB
    /// column default) keep the pre-existing online behavior byte-identical.
    /// </summary>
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

    /// <summary>
    /// True while this order holds a stock reservation (task-storefront-stock-reservation):
    /// the order's quantities were atomically deducted from StoreInventories when the
    /// order was placed. The flag is consumed exactly once — by the Paid transition (no
    /// second deduction) or by a release (cancel, payment failure, expiry) — through
    /// IOrderRepository.TryConsumeStockReservationAsync, a guarded UPDATE, so concurrent
    /// consumers can never double-restore or double-deduct. Orders created before this
    /// change carry false and keep the legacy "deduct on Paid" behavior.
    /// </summary>
    public bool StockReserved { get; private set; }

    /// <summary>
    /// Shared needs-attention flag (#759, also used by #749/#758). Only written by
    /// OrderService under the order's FOR UPDATE row lock.
    /// </summary>
    public OrderAttentionReason AttentionReason { get; private set; }
    public DateTime? AttentionRaisedAt { get; private set; }
    public DateTime? AttentionResolvedAt { get; private set; }
    public Guid? AttentionResolvedBy { get; private set; }

    /// <summary>
    /// Set exactly once, by the guarded UPDATE ... WHERE "StockRestoredAt" IS NULL
    /// (IOrderRepository.TryClaimStockRestoreAsync), when a paid order's stock is restored.
    /// </summary>
    public DateTime? StockRestoredAt { get; private set; }

    /// <summary>
    /// Raises <paramref name="reason"/> unless an unresolved, equally or more severe reason
    /// is already set (PM precedence, #759). Returns true when the stored reason changed.
    /// A resolved flag is replaced by any new reason.
    /// </summary>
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

    /// <summary>True while a reason is raised and no Manager has resolved it (#758).</summary>
    public bool NeedsAttention => AttentionReason != OrderAttentionReason.None && AttentionResolvedAt is null;

    /// <summary>
    /// A Manager marks the active attention flag as handled (#758). The reason is kept for
    /// the record; only resolved at/by are set. Returns false when nothing is active.
    /// </summary>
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

    /// <summary>
    /// #749 (PM call 3): the system resolves an active flag on its own (no Manager), e.g. a
    /// RefundRequired order whose payment was refunded in MercadoPago. Only when
    /// <paramref name="expected"/> is the active reason. ResolvedBy stays null.
    /// </summary>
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

    /// <summary>
    /// #749: a Paid order fully refunded or charged back in MercadoPago. Only from Paid
    /// (an already Refunded order is an idempotent no-op); never through the manual status
    /// endpoint. Stock is restored by OrderService under the same row lock.
    /// </summary>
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
    /// <summary>
    /// Strips the buyer identity from the order when the shopper account is deleted
    /// (Ley 25.326 art. 16). Financial/order-of-sale data stays for the merchant's and the
    /// platform's legal retention duties; the guest order token is revoked.
    /// </summary>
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

    /// <summary>
    /// Units of this line already restored to inventory (#749). Never exceeds
    /// <see cref="Quantity"/>. Full-order restores (#823) and merchant-picked
    /// PartialRefund resolves both advance it.
    /// </summary>
    public decimal QuantityRestored { get; private set; }

    /// <summary>Units still eligible to restore for this line.</summary>
    public decimal RemainingRestorable => Quantity - QuantityRestored;

    public EcommerceOrder Order { get; set; } = null!;

    /// <summary>
    /// Records that <paramref name="quantity"/> more units were restored (#749).
    /// Returns false when quantity is not positive or would exceed what was sold.
    /// </summary>
    public bool TryRecordRestoredQuantity(decimal quantity)
    {
        if (quantity <= 0m || quantity > RemainingRestorable)
        {
            return false;
        }

        QuantityRestored += quantity;
        return true;
    }

    /// <summary>Marks the line fully restored (full-order refund/cancel path).</summary>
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

    /// <summary>
    /// Convenience when <see cref="EcommerceOrderId"/> is filled by the order navigation
    /// on SaveChanges. Still requires an explicit <paramref name="storeId"/> (#1036 S4).
    /// </summary>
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

    /// <summary>Denormalized from <see cref="EcommerceOrder.StoreId"/> (ADR-0008 S4 / #1036).</summary>
    public Guid StoreId { get; private set; }

    public Guid EcommerceOrderId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    /// <summary>
    /// Preference id (or, on rows written before #759, the MP payment id). Never
    /// overwritten by a payment notification since #759.
    /// </summary>
    public string? ProviderReference { get; private set; }

    /// <summary>MercadoPago payment id; one row per payment id (#759).</summary>
    public string? ProviderPaymentId { get; private set; }
    public string? ProviderStatus { get; private set; }
    public DateTime? ProviderStatusAt { get; private set; }
    public decimal? RefundedAmount { get; private set; }

    /// <summary>
    /// Global partial unique index on (Provider, ProviderPaymentId). Built CONCURRENTLY by
    /// AddProviderPaymentIdUniqueIndex (#782) and by the backfill-payment-ids DbScripts job
    /// after the duplicate check; intentionally not modelled in EF.
    /// </summary>
    public const string ProviderPaymentIdUniqueIndexName = "UX_PaymentTransactions_Provider_ProviderPaymentId";

    /// <summary>#1036 L1: composite FK matching denorm StoreId to parent order (SQL migration; not modelled in EF).</summary>
    public const string OrderStoreMatchForeignKeyName = "FK_PaymentTransactions_EcommerceOrders_Id_StoreId";

    /// <summary>#1036 L1: unique (Id, StoreId) on EcommerceOrders supporting the composite FK.</summary>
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

    /// <summary>
    /// Records a MercadoPago payment notification on this row (#759): binds the payment
    /// id (only when the row has none yet; a different id is a programming error) and
    /// stores the status, without touching <see cref="ProviderReference"/>.
    /// </summary>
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

    /// <summary>
    /// #749: amount MercadoPago reports as refunded on this payment, clamped to
    /// [0, Amount] (CK_PaymentTransactions_RefundedAmount).
    /// </summary>
    public void RecordRefundedAmount(decimal refundedAmount)
    {
        RefundedAmount = Math.Clamp(refundedAmount, 0m, Amount);
    }

    public void SetProviderReference(string providerReference)
    {
        ProviderReference = providerReference;
    }
}
