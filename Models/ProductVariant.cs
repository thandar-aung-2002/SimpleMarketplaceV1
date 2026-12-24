using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SimpleMarketplace.Models;

public sealed class ProductVariant
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }

    [Required, StringLength(100, MinimumLength = 1)]
    public string Name { get; set; } = "";

    [StringLength(64)]
    public string? Sku { get; set; }

    public decimal Price { get; set; }
    public decimal StockQuantity { get; set; }
    public decimal ReservedStock { get; set; }
    public decimal LowStockThreshold { get; set; }
    public bool IsActive { get; set; } = true;

    [NotMapped]
    public decimal AvailableStock => Math.Max(0, StockQuantity - ReservedStock);
}
