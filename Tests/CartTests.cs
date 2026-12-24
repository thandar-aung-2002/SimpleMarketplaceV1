using SimpleMarketplace.Models;
using SimpleMarketplace.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace SimpleMarketplace.Tests;

public class CartTests
{
    [Fact]
    public async Task CartPersistsAcrossServiceInstancesAndSupportsQuantityChanges()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("user-1", "buyer@example.com");
        var storeId = await database.AddStoreAsync("user-1");
        var product = new Product
        {
            Name = "Pen",
            Description = "Blue pen",
            Price = 1000,
            StockQuantity = 4,
            SellerId = "user-1",
            StoreId = storeId
        };
        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.Add(product);
            await dbContext.SaveChangesAsync();
        }

        var firstSession = NewCartService(database, "user-1");
        await firstSession.AddToCartAsync(product.Id);
        await firstSession.AddToCartAsync(product.Id);

        var nextSession = NewCartService(database, "user-1");
        var savedItems = await nextSession.GetItemsAsync();
        var savedItem = Assert.Single(savedItems);
        Assert.Equal(2, savedItem.Quantity);
        Assert.Equal(1000, savedItem.UnitPrice);

        await nextSession.DecreaseQuantityAsync(product.Id);
        Assert.Equal(1, Assert.Single(await nextSession.GetItemsAsync()).Quantity);

        await nextSession.IncreaseQuantityAsync(product.Id);
        Assert.Equal(2, Assert.Single(await nextSession.GetItemsAsync()).Quantity);

        await nextSession.RemoveFromCartAsync(product.Id);
        Assert.Empty(await nextSession.GetItemsAsync());
    }

    [Fact]
    public async Task CartIsPrivateToTheSignedInUser()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("user-1", "buyer1@example.com");
        await database.AddUserAsync("user-2", "buyer2@example.com");
        var storeId = await database.AddStoreAsync("user-1");
        var product = new Product { Name = "Book", Description = "Book", Price = 5000, StockQuantity = 2, SellerId = "user-1", StoreId = storeId };
        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.Add(product);
            await dbContext.SaveChangesAsync();
        }

        await NewCartService(database, "user-1").AddToCartAsync(product.Id);

        Assert.Empty(await NewCartService(database, "user-2").GetItemsAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => NewCartService(database, null).GetItemsAsync());
    }

    [Fact]
    public async Task CartRejectsUnavailableProductsAndQuantityOverLimit()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("user-1", "buyer@example.com");
        var deletedProduct = new Product
        {
            Name = "Unavailable",
            Description = "Deleted",
            Price = 1000,
            IsDeleted = true
        };
        var storeId = await database.AddStoreAsync("user-1");
        var product = new Product { Name = "Pen", Description = "Pen", Price = 1000, StockQuantity = 2, SellerId = "user-1", StoreId = storeId };
        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.AddRange(deletedProduct, product);
            await dbContext.SaveChangesAsync();
        }

        var cart = NewCartService(database, "user-1");
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => cart.AddToCartAsync(deletedProduct.Id));

        await cart.AddToCartAsync(product.Id);
        await cart.AddToCartAsync(product.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => cart.AddToCartAsync(product.Id));
        await using (var dbContext = database.CreateContext())
        {
            var item = await dbContext.CartItems.SingleAsync();
            item.Quantity = 1000;
            await dbContext.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => cart.IncreaseQuantityAsync(product.Id));
    }

    private static CartService NewCartService(TestDatabase database, string? userId) =>
        new(database.Factory, new TestAuthenticationStateProvider(userId));
}
