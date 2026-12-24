using System.ComponentModel.DataAnnotations.Schema;

namespace SimpleMarketplace.Models
{
    public class CartItem
    {
        public int Id { get; set; }

        public string UserId { get; set; } = "";

        public int ProductId { get; set; }

        public int? VariantId { get; set; }

        [NotMapped]
        public string? VariantName { get; set; }

        public string ProductName { get; set; } = "";

        public decimal UnitPrice { get; set; }

        public int Quantity { get; set; }

        [NotMapped]
        public string? SellerId { get; set; }

        [NotMapped]
        public int? StoreId { get; set; }

        [NotMapped]
        public string SellerDisplayName { get; set; } = "Marketplace seller";
    }
}
