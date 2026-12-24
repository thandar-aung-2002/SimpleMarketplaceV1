using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;
using Xunit;

namespace SimpleMarketplace.Tests;

public class ProfileManagementTests
{
    [Fact]
    public async Task SignedInUserCanUpdateProfileDetails()
    {
        await using var database = await TestDatabase.CreateAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<MarketplaceDbContext>(options =>
            options.UseSqlite(database.Connection));
        services.AddIdentityCore<ApplicationUser>()
            .AddEntityFrameworkStores<MarketplaceDbContext>();

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = "profile@example.com",
            Email = "profile@example.com",
            FullName = "Old Name"
        };
        Assert.True((await userManager.CreateAsync(user, "Strong!Pass123")).Succeeded);

        user.FullName = "Updated Name";
        user.PhoneNumber = "+959123456789";
        var updateResult = await userManager.UpdateAsync(user);

        Assert.True(updateResult.Succeeded);
        var updatedUser = await userManager.FindByIdAsync(user.Id);
        Assert.Equal("Updated Name", updatedUser!.FullName);
        Assert.Equal("+959123456789", updatedUser.PhoneNumber);
    }
}
