namespace SimpleMarketplace.Models;

public sealed class InventoryMovement
{
    public long Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int? VariantId { get; set; }
    public ProductVariant? Variant { get; set; }
    public decimal PreviousOnHand { get; set; }
    public decimal QuantityChange { get; set; }
    public decimal ResultingOnHand { get; set; }
    public decimal PreviousReserved { get; set; }
    public decimal ResultingReserved { get; set; }
    public string MovementType { get; set; } = "";
    public string Reason { get; set; } = "";
    public string? ResponsibleUserId { get; set; }
    public int? RelatedOrderId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
