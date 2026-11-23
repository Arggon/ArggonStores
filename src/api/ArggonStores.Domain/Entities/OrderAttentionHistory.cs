using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;







public sealed class OrderAttentionHistory : ITenantScoped
{
    private OrderAttentionHistory()
    {
    }

    public Guid Id { get; private set; }


    public Guid StoreId { get; private set; }
    public Guid OrderId { get; private set; }
    public OrderAttentionEvent Event { get; private set; }


    public OrderAttentionReason Reason { get; private set; }


    public string? ProviderPaymentId { get; private set; }


    public DateTime CreatedAt { get; private set; }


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
