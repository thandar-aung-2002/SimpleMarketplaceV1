using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public class AdminService
{
    private readonly IDbContextFactory<MarketplaceDbContext> _contextFactory;
    private readonly AuthenticationStateProvider _authenticationStateProvider;
    private readonly UserManager<ApplicationUser> _userManager;

    public AdminService(
        IDbContextFactory<MarketplaceDbContext> contextFactory,
        AuthenticationStateProvider authenticationStateProvider,
        UserManager<ApplicationUser> userManager)
    {
        _contextFactory = contextFactory;
        _authenticationStateProvider = authenticationStateProvider;
        _userManager = userManager;
    }

    public async Task<List<AdminUserSummary>> GetUsersAsync()
    {
        await EnsureAdminAsync();
        return await _userManager.Users
            .OrderBy(user => user.Email)
            .Select(user => new AdminUserSummary
            {
                Id = user.Id,
                Email = user.Email ?? "",
                FullName = user.FullName,
                LockoutEnd = user.LockoutEnd
            })
            .ToListAsync();
    }

    public async Task SetUserLockedAsync(string userId, bool isLocked)
    {
        var authState = await EnsureAdminAsync();
        var currentUserId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (isLocked && currentUserId == userId)
        {
            throw new InvalidOperationException("You can't lock your own admin account.");
        }

        var user = await _userManager.FindByIdAsync(userId)
            ?? throw new InvalidOperationException("User not found.");
        var enabledResult = await _userManager.SetLockoutEnabledAsync(user, true);
        EnsureIdentitySuccess(enabledResult);
        var result = await _userManager.SetLockoutEndDateAsync(
            user,
            isLocked ? DateTimeOffset.UtcNow.AddYears(100) : null);
        EnsureIdentitySuccess(result);
    }

    public async Task<List<Product>> GetProductsAsync()
    {
        await EnsureAdminAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        return await dbContext.Products
            .AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.Store)
            .Include(product => product.Variants)
            .OrderBy(product => product.Name)
            .ToListAsync();
    }

    public async Task SetProductDeletedAsync(int productId, bool isDeleted)
    {
        await EnsureAdminAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var product = await dbContext.Products.FindAsync(productId)
            ?? throw new InvalidOperationException("Product not found.");
        product.IsDeleted = isDeleted;
        await dbContext.SaveChangesAsync();
    }

    public async Task<List<Store>> GetStoresAsync()
    {
        await EnsureAdminAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        return await dbContext.Stores.AsNoTracking()
            .Include(store => store.Owner)
            .OrderBy(store => store.Name)
            .ToListAsync();
    }

    public async Task SetStoreSuspendedAsync(int storeId, bool isSuspended)
    {
        await EnsureAdminAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var store = await dbContext.Stores.FirstOrDefaultAsync(item => item.Id == storeId)
            ?? throw new InvalidOperationException("Store not found.");
        store.IsSuspended = isSuspended;
        await dbContext.SaveChangesAsync();
    }

    public async Task<List<Category>> GetCategoriesAsync()
    {
        await EnsureAdminAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        return await dbContext.Categories.OrderBy(category => category.Name).ToListAsync();
    }

    public async Task CreateCategoryAsync(string name)
    {
        await EnsureAdminAsync();
        name = NormalizeCategoryName(name);
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        if (await dbContext.Categories.AnyAsync(category => category.Name == name))
        {
            throw new InvalidOperationException("A category with that name already exists.");
        }

        dbContext.Categories.Add(new Category { Name = name });
        await dbContext.SaveChangesAsync();
    }

    public async Task UpdateCategoryAsync(int categoryId, string name, bool isActive)
    {
        await EnsureAdminAsync();
        name = NormalizeCategoryName(name);
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var category = await dbContext.Categories.FindAsync(categoryId)
            ?? throw new InvalidOperationException("Category not found.");
        if (await dbContext.Categories.AnyAsync(item => item.Id != categoryId && item.Name == name))
        {
            throw new InvalidOperationException("A category with that name already exists.");
        }

        category.Name = name;
        category.IsActive = isActive;
        if (!isActive)
        {
            var productsInCategory = await dbContext.Products
                .Where(product => product.CategoryId == categoryId)
                .ToListAsync();
            foreach (var product in productsInCategory)
            {
                product.CategoryId = null;
            }
        }
        await dbContext.SaveChangesAsync();
    }

    private async Task<AuthenticationState> EnsureAdminAsync()
    {
        var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
        if (authState.User.Identity?.IsAuthenticated != true || !authState.User.IsInRole("Admin"))
        {
            throw new UnauthorizedAccessException("Administrator access is required.");
        }

        return authState;
    }

    private static string NormalizeCategoryName(string name)
    {
        name = name?.Trim() ?? "";
        if (name.Length is < 1 or > 80)
        {
            throw new InvalidOperationException("Category names must be between 1 and 80 characters.");
        }

        return name;
    }

    private static void EnsureIdentitySuccess(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                string.Join(" ", result.Errors.Select(error => error.Description)));
        }
    }
}
