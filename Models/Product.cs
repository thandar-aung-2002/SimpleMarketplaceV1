using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SimpleMarketplace.Models;

public class Product
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Product name is required.")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Description is required.")]
    public string Description { get; set; } = "";

    public string ImageUrl { get; set; } = "";

    public string? SellerId { get; set; }

    public int? StoreId { get; set; }

    public Store? Store { get; set; }

    [NotMapped]
    public string SellerDisplayName { get; set; } = "Marketplace seller";

    public int? CategoryId { get; set; }

    public Category? Category { get; set; }

    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "Stock must be between 0 and 1,000,000.")]
    public decimal StockQuantity { get; set; }

    public decimal ReservedStock { get; set; }

    [Range(typeof(decimal), "0", "1000000")]
    public decimal LowStockThreshold { get; set; }

    [Required, StringLength(20)]
    public string Unit { get; set; } = "piece";

    public decimal Price { get; set; }

    public bool IsVariantProduct { get; set; }

    public List<ProductVariant> Variants { get; set; } = new();

    [NotMapped]
    public decimal AvailableStock => IsVariantProduct
        ? Variants.Where(variant => variant.IsActive).Sum(variant => variant.AvailableStock)
        : Math.Max(0, StockQuantity - ReservedStock);

    [NotMapped]
    public decimal DisplayPrice => IsVariantProduct
        ? Variants.Where(variant => variant.IsActive && variant.AvailableStock > 0).Select(variant => variant.Price).DefaultIfEmpty(0).Min()
        : Price;

    public bool IsDeleted { get; set; } = false;
}
