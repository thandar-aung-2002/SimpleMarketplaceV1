using System.ComponentModel.DataAnnotations.Schema;

namespace SimpleMarketplace.Models
{
    public class OrderItem
    {
        public int Id { get; set; }
        public int OrderId { get; set; }
        public Order? Order { get; set; }
        public int ProductId { get; set; }
        public int? VariantId { get; set; }
        public string? VariantName { get; set; }
        public string? SellerId { get; set; }
        public int? StoreId { get; set; }
        public string Status { get; set; } = "Pending";
        public string ProductName { get; set; } = "";
        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }
        public decimal Subtotal { get; set; }
        public int? StoreOrderId { get; set; }
        public StoreOrder? StoreOrder { get; set; }

        [NotMapped]
        public string SellerDisplayName { get; set; } = "Marketplace seller";
    }
}
