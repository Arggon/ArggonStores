namespace ArggonStores.Application.Common;

/// <summary>
/// Operational kill-switch for IVA computation (task-flag-disable-taxes). When
/// <see cref="TaxesEnabled"/> is false, every NEW sale/cart/order computes tax 0
/// and the tax-rate-bearing snapshots are stamped 0; stored historic rows keep
/// their snapshots and <c>Product.TaxRate</c> values are never rewritten. It is
/// an ops toggle, not a security boundary.
/// </summary>
public interface ITaxPolicy
{
    /// <summary>Whether IVA is computed for new sales, carts and orders.</summary>
    bool TaxesEnabled { get; }
}
