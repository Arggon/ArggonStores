using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class Category
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? ParentCategoryId { get; set; }

    /// <summary>
    /// Who owns the category (issue #729). <see cref="OwnerType.Store"/> categories can
    /// only be edited or deleted by <see cref="OwnerStoreId"/>; <see cref="OwnerType.Platform"/>
    /// categories are read-only for every store.
    /// </summary>
    public OwnerType OwnerType { get; set; } = OwnerType.Platform;

    /// <summary>Owning store; set exactly when <see cref="OwnerType"/> is <see cref="OwnerType.Store"/>.</summary>
    public Guid? OwnerStoreId { get; set; }

    /// <summary>
    /// Deny by default: only a Store-owned category owned by <paramref name="storeId"/> qualifies.
    /// TODO(#729): a future platform-admin role should be able to manage Platform-owned categories.
    /// </summary>
    public bool IsOwnedBy(Guid storeId) => OwnerType == OwnerType.Store && OwnerStoreId == storeId;
    public Category? ParentCategory { get; set; }
    public ICollection<Category> Children { get; set; } = new List<Category>();
    public ICollection<Product> Products { get; set; } = new List<Product>();
}
