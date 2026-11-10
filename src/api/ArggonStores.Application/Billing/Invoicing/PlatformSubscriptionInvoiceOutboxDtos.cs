namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>Claimed Pending <c>SubscriptionInvoiceHook</c> row for the platform invoicing worker.</summary>
public sealed record PlatformSubscriptionInvoiceHookClaim(
    Guid HookId,
    Guid StoreId,
    Guid StoreSubscriptionId,
    string AuthorizedPaymentId,
    decimal AmountArs,
    DateTime CreatedAtUtc);

/// <summary>
/// Pending hook past the issue SLA that is stuck (held claim lease, or invoice in
/// Requesting/Unknown — neither is claimable for auto-issue this sweep).
/// </summary>
public sealed record PlatformSubscriptionInvoiceSlaBreach(
    Guid HookId,
    Guid StoreId,
    DateTime CreatedAtUtc);
