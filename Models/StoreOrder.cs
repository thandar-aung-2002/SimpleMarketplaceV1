namespace SimpleMarketplace.Models;

public sealed class StoreOrder
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int StoreId { get; set; }
    public Store? Store { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "Pending";
    public List<OrderItem> Items { get; set; } = new();
    public List<CancellationRequest> CancellationRequests { get; set; } = new();
    public decimal TotalAmount => Items.Sum(item => item.Subtotal);
}
