namespace SimpleMarketplace.Models;

public sealed class SellerStoreProfile
{
    public int StoreId { get; init; }
    public string SellerId { get; init; } = "";
    public string DisplayName { get; init; } = "Seller";
    public string Description { get; init; } = "";
    public bool IsSuspended { get; init; }
    public int ActiveListingCount { get; init; }
    public decimal AvailableUnits { get; init; }
    public int OrderLineCount { get; init; }
    public decimal UnitsSold { get; init; }
    public decimal SalesTotal { get; init; }
    public List<Product> Products { get; init; } = new();
}
