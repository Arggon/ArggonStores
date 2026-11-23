using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class Category
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? ParentCategoryId { get; set; }






    public OwnerType OwnerType { get; set; } = OwnerType.Platform;


    public Guid? OwnerStoreId { get; set; }





    public bool IsOwnedBy(Guid storeId) => OwnerType == OwnerType.Store && OwnerStoreId == storeId;
    public Category? ParentCategory { get; set; }
    public ICollection<Category> Children { get; set; } = new List<Category>();
    public ICollection<Product> Products { get; set; } = new List<Product>();
}
