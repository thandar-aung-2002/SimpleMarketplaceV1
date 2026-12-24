using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;
using Xunit;

namespace SimpleMarketplace.Tests;

public class RegistrationTests
{
    [Fact]
    public async Task ValidRegistrationCreatesIdentityUser()
    {
        await using var database = await TestDatabase.CreateAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<MarketplaceDbContext>(options =>
            options.UseSqlite(database.Connection));
        services.AddIdentityCore<ApplicationUser>(options =>
            options.User.RequireUniqueEmail = true)
            .AddEntityFrameworkStores<MarketplaceDbContext>();

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var model = new RegisterModel
        {
            Email = "buyer@example.com",
            Password = "Strong!Pass123",
            ConfirmPassword = "Strong!Pass123"
        };
        var validationResults = new List<ValidationResult>();
        Assert.True(Validator.TryValidateObject(
            model,
            new ValidationContext(model),
            validationResults,
            validateAllProperties: true));

        var user = new ApplicationUser
        {
            UserName = model.Email,
            Email = model.Email,
            FullName = model.Email
        };
        var result = await userManager.CreateAsync(user, model.Password);

        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        Assert.Equal(model.Email, user.Email);
        Assert.NotNull(await userManager.FindByEmailAsync(model.Email));
    }

    [Fact]
    public void RegistrationRejectsMismatchedPasswords()
    {
        var model = new RegisterModel
        {
            Email = "buyer@example.com",
            Password = "Strong!Pass123",
            ConfirmPassword = "Different!Pass123"
        };
        var validationResults = new List<ValidationResult>();

        Assert.False(Validator.TryValidateObject(
            model,
            new ValidationContext(model),
            validationResults,
            validateAllProperties: true));
        Assert.Contains(validationResults, result =>
            result.MemberNames.Contains(nameof(RegisterModel.ConfirmPassword)));
    }
}
