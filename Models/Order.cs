namespace SimpleMarketplace.Models
{
    public class Order
    {
        public int Id { get; set; }
        public string OrderNumber { get; set; } = "";
        public string RecipientName { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        public string RegionOrState { get; set; } = "";
        public string Township { get; set; } = "";
        public string DeliveryAddress { get; set; } = "";
        public decimal TotalAmount { get; set; }
        public DateTime CreatedAt { get; set; }
        public string Status { get; set; } = "Pending";
        public List<OrderItem> OrderItems { get; set; } = new();
        public List<StoreOrder> StoreOrders { get; set; } = new();
        public string? UserId { get; set; }
        public ApplicationUser? User { get; set; }
    }
}
