using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Models;
using SimpleMarketplace.Services;
using Xunit;

namespace SimpleMarketplace.Tests;

public class ProductDiscoveryAndReviewTests
{
    [Fact]
    public async Task SearchFiltersByTextCategoryAndPrice()
    {
        await using var database = await TestDatabase.CreateAsync();
        var authProvider = new TestAuthenticationStateProvider(null);
        var productService = new ProductService(database.Factory, authProvider);
        var categories = await productService.GetCategoriesAsync();
        var books = categories.Single(category => category.Name == "Books");
        await database.AddUserAsync("seller-1", "seller@example.com");
        var storeId = await database.AddStoreAsync("seller-1");

        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.AddRange(
                new Product { Name = "Notebook", Description = "Paper pages", Price = 2500, CategoryId = books.Id, StockQuantity = 2, SellerId = "seller-1", StoreId = storeId },
                new Product { Name = "Travel Mug", Description = "Keeps drinks warm", Price = 12000, StockQuantity = 1, SellerId = "seller-1", StoreId = storeId },
                new Product { Name = "Old Notebook", Description = "Discontinued", Price = 1000, CategoryId = books.Id, IsDeleted = true, StockQuantity = 1, SellerId = "seller-1", StoreId = storeId });
            await dbContext.SaveChangesAsync();
        }

        var matches = await productService.SearchAsync("note", books.Id, 2000, 3000);

        var result = Assert.Single(matches);
        Assert.Equal("Notebook", result.Name);
        Assert.Equal("Books", result.Category?.Name);
    }

    [Fact]
    public async Task ReviewRequiresPurchaseAndCanBeUpdatedByItsAuthor()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("buyer-1", "buyer@example.com");
        await database.AddUserAsync("buyer-2", "other@example.com");
        var storeId = await database.AddStoreAsync("buyer-2");
        var product = new Product { Name = "Tea", Description = "Green tea", Price = 3000, StockQuantity = 2, SellerId = "buyer-2", StoreId = storeId };
        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.Add(product);
            await dbContext.SaveChangesAsync();
        }

        var otherProvider = new TestAuthenticationStateProvider("buyer-2");
        var otherReviews = new ProductReviewService(database.Factory, otherProvider);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => otherReviews.SubmitAsync(product.Id, 4, "Nice tea"));

        var buyerProvider = new TestAuthenticationStateProvider("buyer-1");
        var buyerCart = new CartService(database.Factory, buyerProvider);
        await buyerCart.AddToCartAsync(product.Id);
        var orderService = new OrderService(database.Factory, buyerProvider, buyerCart);
        await orderService.CreateOrderAsync(
            new DeliveryInformation
            {
                RecipientName = "Buyer",
                PhoneNumber = "+959123456789",
                RegionOrState = "Yangon",
                Township = "Kamayut",
                Address = "Test Street"
            },
            await buyerCart.GetItemsAsync());

        var buyerReviews = new ProductReviewService(database.Factory, buyerProvider);
        await buyerReviews.SubmitAsync(product.Id, 4, "Nice tea");
        await buyerReviews.SubmitAsync(product.Id, 5, "Excellent tea");

        var review = Assert.Single(await buyerReviews.GetForProductAsync(product.Id));
        Assert.Equal("buyer-1", review.UserId);
        Assert.Equal(5, review.Rating);
        Assert.Equal("Excellent tea", review.Comment);
    }
}
