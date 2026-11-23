namespace ArggonStores.Application.Billing.Invoicing;













public sealed record PlatformSubscriptionInvoiceHookClaim(
    Guid HookId,
    Guid StoreId,
    Guid StoreSubscriptionId,
    string AuthorizedPaymentId,
    decimal AmountArs,
    DateTime CreatedAtUtc,
    DateTime LeaseUntilUtc,
    DateOnly? InvoiceDateOverride = null);





public sealed record PlatformSubscriptionInvoiceSlaBreach(
    Guid HookId,
    Guid StoreId,
    DateTime CreatedAtUtc);
