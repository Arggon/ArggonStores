using System.ComponentModel.DataAnnotations;

namespace ArggonStores.Application.DTOs;

public class CreateOrUpdateCartRequest
{
    public Guid? CartId { get; set; }

    [EmailAddress]
    [StringLength(255)]
    public string? CustomerEmail { get; set; }

    [Required]
    [MinLength(1, ErrorMessage = "At least one item is required.")]
    public List<CartLineRequest> Items { get; set; } = [];
}

public class CartLineRequest
{
    [Required]
    public Guid ProductId { get; set; }

    [Required]
    [Range(0.01, 9999.99, ErrorMessage = "Quantity must be between 0.01 and 9999.99")]
    public decimal Quantity { get; set; }
}

public class EcommerceCartDto
{
    public Guid Id { get; set; }
    public string? CustomerEmail { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<EcommerceCartItemDto> Items { get; set; } = [];
}

public class PublicCartDto
{
    public Guid Id { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<EcommerceCartItemDto> Items { get; set; } = [];
}

public class EcommerceCartItemDto
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineSubTotal { get; set; }
    public decimal LineTaxTotal { get; set; }
    public decimal LineTotal { get; set; }
}
