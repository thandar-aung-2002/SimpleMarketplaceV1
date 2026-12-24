namespace SimpleMarketplace.Models;

public class SellerOrderSummary
{
    public int OrderId { get; set; }
    public int StoreOrderId { get; set; }
    public string StoreName { get; set; } = "";
    public string OrderNumber { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string Status { get; set; } = "";
    public string RecipientName { get; set; } = "";
    public string PhoneNumber { get; set; } = "";
    public string RegionOrState { get; set; } = "";
    public string Township { get; set; } = "";
    public string DeliveryAddress { get; set; } = "";
    public List<OrderItem> Items { get; set; } = new();
    public decimal SellerTotal => Items.Sum(item => item.Subtotal);
}
