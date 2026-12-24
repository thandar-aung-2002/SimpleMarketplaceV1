using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;
using SimpleMarketplace.Services;
using Xunit;

namespace SimpleMarketplace.Tests;

public class AdminManagementTests
{
    [Fact]
    public async Task AdminCanManageCategoriesAndProductVisibility()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("admin-1", "admin@example.com");
        var storeId = await database.AddStoreAsync("admin-1");
        var product = new Product { Name = "Admin item", Description = "Test", Price = 100, StockQuantity = 1, SellerId = "admin-1", StoreId = storeId };
        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.Add(product);
            await dbContext.SaveChangesAsync();
        }

        using var provider = BuildIdentityProvider(database);
        using var scope = provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByIdAsync("admin-1");
        Assert.NotNull(admin);
        var service = new AdminService(
            database.Factory,
            new TestAuthenticationStateProvider("admin-1", "Admin"),
            userManager);

        await service.CreateCategoryAsync("  Collectibles  ");
        var category = (await service.GetCategoriesAsync()).Single(item => item.Name == "Collectibles");
        await using (var dbContext = database.CreateContext())
        {
            var savedProduct = await dbContext.Products.SingleAsync();
            savedProduct.CategoryId = category.Id;
            await dbContext.SaveChangesAsync();
        }
        await service.UpdateCategoryAsync(category.Id, "Collectibles & Crafts", false);
        await service.SetProductDeletedAsync(product.Id, true);

        Assert.Equal("Collectibles & Crafts", (await service.GetCategoriesAsync()).Single(item => item.Id == category.Id).Name);
        Assert.False((await service.GetCategoriesAsync()).Single(item => item.Id == category.Id).IsActive);
        Assert.True((await service.GetProductsAsync()).Single().IsDeleted);
        await using var verifyContext = database.CreateContext();
        Assert.Null((await verifyContext.Products.SingleAsync()).CategoryId);
    }

    [Fact]
    public async Task NonAdminCannotManageCategories()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("user-1", "buyer@example.com");
        using var provider = BuildIdentityProvider(database);
        using var scope = provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var service = new AdminService(
            database.Factory,
            new TestAuthenticationStateProvider("user-1"),
            userManager);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateCategoryAsync("Blocked"));
    }

    private static ServiceProvider BuildIdentityProvider(TestDatabase database)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<MarketplaceDbContext>(options =>
            options.UseSqlite(database.Connection));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<MarketplaceDbContext>();
        return services.BuildServiceProvider();
    }
}
