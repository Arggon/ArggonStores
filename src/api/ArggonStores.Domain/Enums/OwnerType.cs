namespace ArggonStores.Domain.Enums;

/// <summary>
/// Who owns a catalog row (product or category), issue #729. Stored as smallint.
/// </summary>
public enum OwnerType : short
{
    /// <summary>Owned by one store (<c>OwnerStoreId</c> is set); only that store may edit or delete it.</summary>
    Store = 1,

    /// <summary>
    /// Owned by the platform (<c>OwnerStoreId</c> is null), e.g. a product shared by several
    /// stores. No store may edit or delete it.
    /// TODO(#729): let a future platform-admin role manage Platform-owned rows.
    /// </summary>
    Platform = 2

    // 3 is reserved for Manufacturer; do not reuse it.
}
