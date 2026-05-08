using System.ComponentModel.DataAnnotations;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.DTOs;

public class CreateOrderRequest
{
    [Required]
    public Guid CartId { get; set; }

    [Required]
    [StringLength(200)]
    public string CustomerName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(255)]
    public string CustomerEmail { get; set; } = string.Empty;

    [StringLength(20)]
    public string? CustomerPhone { get; set; }

    [Required]
    public FulfillmentMethod FulfillmentMethod { get; set; }

    [StringLength(500)]
    public string? ShippingAddressLine1 { get; set; }

    [StringLength(500)]
    public string? ShippingAddressLine2 { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(100)]
    public string? StateOrProvince { get; set; }

    [StringLength(20)]
    public string? PostalCode { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }
}

public class EcommerceOrderDto
{
    public Guid Id { get; set; }
    public Guid SourceCartId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string? CustomerPhone { get; set; }
    public string FulfillmentMethod { get; set; } = string.Empty;
    public string? ShippingAddressLine1 { get; set; }
    public string? ShippingAddressLine2 { get; set; }
    public string? City { get; set; }
    public string? StateOrProvince { get; set; }
    public string? PostalCode { get; set; }
    public string? Notes { get; set; }
    public string? OrderToken { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public string Status { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? ProcessedBy { get; set; }
    public List<EcommerceOrderItemDto> Items { get; set; } = [];
}

public class EcommerceOrderItemDto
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

public class PublicOrderDto
{
    public Guid Id { get; set; }
    public string Status { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public List<EcommerceOrderItemDto> Items { get; set; } = [];
}

public class AnonymousOrderResponseDto
{
    public Guid Id { get; set; }
    public string? OrderToken { get; set; }
    public string Status { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
}
