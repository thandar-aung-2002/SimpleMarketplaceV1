using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public sealed class SellerService(IDbContextFactory<MarketplaceDbContext> contextFactory)
{
    public async Task<SellerStoreProfile?> GetStoreAsync(string sellerId)
    {
        if (string.IsNullOrWhiteSpace(sellerId))
        {
            return null;
        }

        await using var dbContext = await contextFactory.CreateDbContextAsync();
        var seller = await dbContext.Stores.AsNoTracking()
            .Where(store => store.OwnerId == sellerId)
            .Select(store => new
            {
                store.Id,
                store.OwnerId,
                store.Name,
                store.Description,
                store.IsSuspended
            })
            .FirstOrDefaultAsync();
        if (seller == null)
        {
            return null;
        }

        var products = await dbContext.Products.AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.Variants.Where(variant => variant.IsActive && variant.StockQuantity > variant.ReservedStock))
            .Where(product => product.StoreId == seller.Id && !seller.IsSuspended && !product.IsDeleted)
            .Where(product => product.IsVariantProduct
                ? product.Variants.Any(variant => variant.IsActive && variant.StockQuantity > variant.ReservedStock)
                : product.StockQuantity > product.ReservedStock)
            .OrderBy(product => product.Name)
            .ToListAsync();
        foreach (var product in products)
        {
            product.SellerDisplayName = seller.Name;
        }

        var orderItems = await dbContext.OrderItems.AsNoTracking()
            .Where(item => item.StoreId == seller.Id && item.Status != "Cancelled" && item.Status != "Rejected")
            .Select(item => new { item.Quantity, item.Subtotal, item.Status })
            .ToListAsync();

        return new SellerStoreProfile
        {
            StoreId = seller.Id,
            SellerId = seller.OwnerId,
            DisplayName = seller.Name,
            Description = seller.Description,
            IsSuspended = seller.IsSuspended,
            ActiveListingCount = products.Count,
            AvailableUnits = products.Sum(product => product.AvailableStock),
            OrderLineCount = orderItems.Count,
            UnitsSold = orderItems.Sum(item => item.Quantity),
            SalesTotal = orderItems.Sum(item => item.Subtotal),
            Products = products
        };
    }

    public async Task<SellerStoreProfile?> GetStoreByIdAsync(int storeId)
    {
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        var ownerId = await dbContext.Stores.AsNoTracking()
            .Where(store => store.Id == storeId)
            .Select(store => store.OwnerId)
            .FirstOrDefaultAsync();
        return ownerId == null ? null : await GetStoreAsync(ownerId);
    }
}
