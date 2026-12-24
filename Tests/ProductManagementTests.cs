using SimpleMarketplace.Models;
using SimpleMarketplace.Services;
using Xunit;

namespace SimpleMarketplace.Tests;

public class ProductManagementTests
{
    [Fact]
    public async Task ProductCanBeCreatedEditedDeletedAndRestored()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("seller-1", "seller@example.com");
        await database.AddStoreAsync("seller-1");
        var service = new ProductService(
            database.Factory,
            new TestAuthenticationStateProvider("seller-1"));
        var category = (await service.GetCategoriesAsync()).First();
        var product = new Product
        {
            Name = "Notebook",
            Description = "A lined notebook",
            ImageUrl = "https://example.test/notebook.jpg",
            Price = 2500,
            CategoryId = category.Id,
            StockQuantity = 12
        };

        await service.CreateAsync(product);
        var created = await service.GetByIdAsync(product.Id);
        Assert.NotNull(created);
        Assert.Equal(product.ImageUrl, created.ImageUrl);
        Assert.Equal("seller-1", created.SellerId);
        Assert.Equal(category.Name, created.Category?.Name);

        created.Name = "Updated Notebook";
        created.Price = 3000;
        await service.UpdateAsync(created);
        Assert.Equal("Updated Notebook", (await service.GetByIdAsync(product.Id))!.Name);
        Assert.Equal(3000, (await service.GetByIdAsync(product.Id))!.Price);

        await service.DeleteAsync(product.Id);
        Assert.Empty(await service.GetAllAsync());
        Assert.Single(await service.GetSellerProductsAsync(includeDeleted: true));

        await service.RestoreAsync(product.Id);
        Assert.Single(await service.GetAllAsync());
        Assert.Empty(await service.GetSellerProductsAsync(includeDeleted: true));
    }

    [Fact]
    public async Task SellerCannotEditAnotherSellersProduct()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("seller-1", "seller1@example.com");
        await database.AddUserAsync("seller-2", "seller2@example.com");
        await database.AddStoreAsync("seller-1");
        await database.AddStoreAsync("seller-2");

        var firstSeller = new ProductService(
            database.Factory,
            new TestAuthenticationStateProvider("seller-1"));
        var secondSeller = new ProductService(
            database.Factory,
            new TestAuthenticationStateProvider("seller-2"));
        var product = new Product
        {
            Name = "Lamp",
            Description = "Desk lamp",
            Price = 10000,
            StockQuantity = 2
        };
        await firstSeller.CreateAsync(product);

        Assert.Null(await secondSeller.GetSellerProductByIdAsync(product.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => secondSeller.DeleteAsync(product.Id));
    }
}
