namespace SimpleMarketplace.Models;

public sealed class InventoryAlert
{
    public long Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int? VariantId { get; set; }
    public ProductVariant? Variant { get; set; }
    public string Type { get; set; } = "";
    public decimal AvailableQuantity { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDismissed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
}
