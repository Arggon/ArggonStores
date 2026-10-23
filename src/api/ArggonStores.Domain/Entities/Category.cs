namespace ArggonStores.Domain.Entities;

public class Category
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? ParentCategoryId { get; set; }

    /// <summary>
    /// Store that owns the category and is the only one allowed to edit or delete
    /// it (issue #729). Null for legacy categories shared by several stores.
    /// </summary>
    public Guid? OwnerStoreId { get; set; }
    public Category? ParentCategory { get; set; }
    public ICollection<Category> Children { get; set; } = new List<Category>();
    public ICollection<Product> Products { get; set; } = new List<Product>();
}
