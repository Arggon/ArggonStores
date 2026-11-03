namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>Claimed Pending <c>SubscriptionInvoiceHook</c> row for the platform invoicing worker.</summary>
public sealed record PlatformSubscriptionInvoiceHookClaim(
    Guid HookId,
    Guid StoreId,
    Guid StoreSubscriptionId,
    string AuthorizedPaymentId,
    decimal AmountArs,
    DateTime CreatedAtUtc);
