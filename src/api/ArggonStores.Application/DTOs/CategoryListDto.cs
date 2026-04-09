namespace ArggonStores.Application.DTOs;

public class CategoryListDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? ParentCategoryId { get; set; }
    public string? ParentName { get; set; }
    public int ProductCount { get; set; }
}
