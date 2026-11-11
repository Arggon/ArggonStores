using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Append-only audit row for an order's attention flag (#783). One row each time
/// <see cref="EcommerceOrder.AttentionReason"/> is set or overwritten, and one when a Manager
/// resolves it. Rows are never updated or deleted: the entity has no mutators, the repository
/// has no update or delete path, and a database trigger rejects UPDATE and DELETE.
/// </summary>
public sealed class OrderAttentionHistory : ITenantScoped
{
    private OrderAttentionHistory()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Store of the order; the insert trigger checks it matches the order's store.</summary>
    public Guid StoreId { get; private set; }
    public Guid OrderId { get; private set; }
    public OrderAttentionEvent Event { get; private set; }

    /// <summary>The reason raised, or the reason that was resolved.</summary>
    public OrderAttentionReason Reason { get; private set; }

    /// <summary>MercadoPago payment id that triggered the raise, when there was one.</summary>
    public string? ProviderPaymentId { get; private set; }

    /// <summary>When the event happened (the resolve time for a Resolved row).</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>The Manager who resolved it (Resolved rows only). Staff-visible to store admins only.</summary>
    public Guid? ResolvedBy { get; private set; }

    public static OrderAttentionHistory Raised(EcommerceOrder order, OrderAttentionReason reason, string? providerPaymentId, DateTime at) =>
        Create(order, OrderAttentionEvent.Raised, reason, providerPaymentId, at, null);

    public static OrderAttentionHistory Resolved(EcommerceOrder order, OrderAttentionReason reason, Guid resolvedBy, DateTime at) =>
        Create(order, OrderAttentionEvent.Resolved, reason, null, at, resolvedBy);

    private static OrderAttentionHistory Create(EcommerceOrder order, OrderAttentionEvent evt, OrderAttentionReason reason, string? paymentId, DateTime at, Guid? resolvedBy)
    {
        if (reason == OrderAttentionReason.None)
        {
            throw new DomainValidationException("An attention reason is required.");
        }

        return new OrderAttentionHistory
        {
            Id = Guid.NewGuid(),
            StoreId = order.StoreId,
            OrderId = order.Id,
            Event = evt,
            Reason = reason,
            ProviderPaymentId = paymentId,
            CreatedAt = at,
            ResolvedBy = resolvedBy,
        };
    }
}
