namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>Claimed Pending <c>SubscriptionInvoiceHook</c> row for the platform invoicing worker.</summary>
/// <param name="LeaseUntilUtc">
/// Lease-until written to <c>UpdatedAt</c> at claim time. Passed back into
/// <see cref="IPlatformSubscriptionInvoiceOutbox.RenewLeaseAsync"/> so a late renew after
/// another worker steals the row matches 0 rows (M1 ownership CAS; no LeaseOwner column).
/// </param>
public sealed record PlatformSubscriptionInvoiceHookClaim(
    Guid HookId,
    Guid StoreId,
    Guid StoreSubscriptionId,
    string AuthorizedPaymentId,
    decimal AmountArs,
    DateTime CreatedAtUtc,
    DateTime LeaseUntilUtc);

/// <summary>
/// Pending hook past the issue SLA that is stuck (held claim lease, or invoice in
/// Requesting/Unknown — neither is claimable for auto-issue this sweep).
/// </summary>
public sealed record PlatformSubscriptionInvoiceSlaBreach(
    Guid HookId,
    Guid StoreId,
    DateTime CreatedAtUtc);
