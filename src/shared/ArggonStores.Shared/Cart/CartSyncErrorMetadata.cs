namespace ArggonStores.Shared.Cart;

/// <summary>
/// Metadata keys carried alongside cart sync errors (ProblemDetails extensions),
/// shared between the API mapping layer and the Blazor client parser.
/// </summary>
/// <remarks>
/// <para>
/// Contract (task-issue-33): each key is emitted by <c>CartService.UpsertCartAsync</c>
/// for a specific error code (see <see cref="CartErrorCodes"/>) and consumed by
/// <c>StorefrontCartState.RecordLineErrorFromSyncFailure</c>. The client parses every
/// entry defensively — a missing, mistyped, or unresolvable value degrades to the
/// pre-existing generic handling, never throws.
/// </para>
/// <para>
/// Emission is pinned by <c>tests/ArggonStores.Api.Tests</c> (CartService and
/// ErrorHttpMapper suites) and documented in
/// <c>docs/specs/spec-controller-error-handling-038.md</c>; consumption is pinned by
/// <c>tests/ArggonStores.Web.Tests</c> (StorefrontCartState suite) and
/// <c>docs/specs/spec-storefront-cart-sync-feedback-117.md</c>.
/// </para>
/// </remarks>
public static class CartSyncErrorMetadata
{
    /// <summary>
    /// Identity of the cart line a coded rejection is about (string GUID). Emitted by
    /// <c>insufficient-stock</c> and <c>quantity-too-large</c>. Consumed client-side to
    /// attach the per-line error to the exact rejected line — the upsert carries the
    /// whole cart, so the rejected line may differ from the line the buyer just mutated
    /// (e.g. a stale localStorage line whose stock shrank). Falls back to the mutated
    /// line when the key is absent or the id is unknown locally.
    /// </summary>
    public const string ProductId = "productId";

    /// <summary>
    /// Adjust-to value for the rejected line (number ≥ 0): min(available stock, requested
    /// quantity) (task-issue-32). Emitted by <c>insufficient-stock</c>. The rejection only
    /// fires when the requested quantity exceeds available stock, so the reported value
    /// always equals the quantity the line can be adjusted to — the server never publishes
    /// a raw live-stock readout beyond what the caller's own request implies. Consumed
    /// client-side as the banner's available quantity and the "adjust to available stock"
    /// recovery target; only values > 0 enable the recovery action (a reported 0 is
    /// honored as-is).
    /// </summary>
    public const string AvailableQuantity = "availableQuantity";

    /// <summary>
    /// Quantity the rejected request asked for on the offending line (number > 0).
    /// Emitted by <c>insufficient-stock</c> and <c>quantity-too-large</c>. Consumed
    /// client-side in the insufficient-stock copy ("pediste X … solo quedan Y").
    /// </summary>
    public const string RequestedQuantity = "requestedQuantity";

    /// <summary>
    /// Maximum accepted lines per upsert request (number). Emitted by
    /// <c>too-many-lines</c>. Currently informational: no client surface renders it (the
    /// line-cap banner uses fixed copy), but the value is part of the pinned response
    /// contract — removing or renaming it is a breaking contract change, not dead code.
    /// </summary>
    public const string MaxLines = "maxLines";

    /// <summary>
    /// Maximum accepted Quantity per cart line (issue #46; number). Emitted by
    /// <c>quantity-too-large</c>. Currently informational: no client surface renders it
    /// (the quantity-cap banner uses fixed copy), but the value is part of the pinned
    /// response contract — removing or renaming it is a breaking contract change, not
    /// dead code.
    /// </summary>
    public const string MaxQuantity = "maxQuantity";
}
