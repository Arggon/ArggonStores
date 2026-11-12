namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>Claimed Pending <c>SubscriptionInvoiceHook</c> row for the platform invoicing worker.</summary>
/// <param name="LeaseUntilUtc">
/// Lease-until written to <c>UpdatedAt</c> at claim time (or the value returned by a
/// successful <see cref="IPlatformSubscriptionInvoiceOutbox.RenewLeaseAsync"/>). Passed
/// back into renew and the park CAS so a late write after another worker steals the
/// row matches 0 rows (M1 ownership CAS; no LeaseOwner column).
/// </param>
/// <param name="InvoiceDateOverride">
/// Audited ops re-date (ART business date) set by the #1266 parked-hook resolution. When present
/// it is the <c>CbteFch</c> basis and window-gate date instead of the <c>CreatedAt</c>-derived ART
/// date. <see langword="null"/> for every hook the worker itself enqueues.
/// </param>
public sealed record PlatformSubscriptionInvoiceHookClaim(
    Guid HookId,
    Guid StoreId,
    Guid StoreSubscriptionId,
    string AuthorizedPaymentId,
    decimal AmountArs,
    DateTime CreatedAtUtc,
    DateTime LeaseUntilUtc,
    DateOnly? InvoiceDateOverride = null);

/// <summary>
/// Pending hook past the issue SLA that is stuck (held claim lease, or invoice in
/// Requesting/Unknown — neither is claimable for auto-issue this sweep).
/// </summary>
public sealed record PlatformSubscriptionInvoiceSlaBreach(
    Guid HookId,
    Guid StoreId,
    DateTime CreatedAtUtc);
