using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public sealed class StoreService(
    IDbContextFactory<MarketplaceDbContext> contextFactory,
    AuthenticationStateProvider authenticationStateProvider)
{
    public async Task<Store?> GetMineAsync()
    {
        var ownerId = await GetOwnerIdAsync();
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        return await dbContext.Stores.AsNoTracking()
            .FirstOrDefaultAsync(store => store.OwnerId == ownerId);
    }

    public async Task<Store> CreateAsync(string name, string? description)
    {
        var ownerId = await GetOwnerIdAsync();
        name = NormalizeName(name);
        description = NormalizeDescription(description);

        await using var dbContext = await contextFactory.CreateDbContextAsync();
        if (await dbContext.Stores.AnyAsync(store => store.OwnerId == ownerId))
        {
            throw new InvalidOperationException("This account has already created a store. Store ownership is permanent.");
        }
        if (await dbContext.Stores.AnyAsync(store => store.Name == name))
        {
            throw new InvalidOperationException("A store with that name already exists.");
        }

        var store = new Store
        {
            OwnerId = ownerId,
            Name = name,
            Description = description,
            CreatedAt = DateTime.UtcNow
        };
        dbContext.Stores.Add(store);
        await dbContext.SaveChangesAsync();
        return store;
    }

    public async Task UpdateAsync(int storeId, string name, string? description)
    {
        var ownerId = await GetOwnerIdAsync();
        name = NormalizeName(name);
        description = NormalizeDescription(description);
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        var store = await dbContext.Stores.FirstOrDefaultAsync(item =>
            item.Id == storeId && item.OwnerId == ownerId)
            ?? throw new InvalidOperationException("You can only manage your own store.");
        if (await dbContext.Stores.AnyAsync(item => item.Id != storeId && item.Name == name))
        {
            throw new InvalidOperationException("A store with that name already exists.");
        }

        store.Name = name;
        store.Description = description;
        await dbContext.SaveChangesAsync();
    }

    public async Task SetSuspendedAsync(int storeId, bool suspended)
    {
        var ownerId = await GetOwnerIdAsync();
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        var store = await dbContext.Stores.FirstOrDefaultAsync(item =>
            item.Id == storeId && item.OwnerId == ownerId)
            ?? throw new InvalidOperationException("You can only manage your own store.");
        store.IsSuspended = suspended;
        await dbContext.SaveChangesAsync();
    }

    private async Task<string> GetOwnerIdAsync()
    {
        var authState = await authenticationStateProvider.GetAuthenticationStateAsync();
        return authState.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new UnauthorizedAccessException("Please sign in to manage a store.");
    }

    private static string NormalizeName(string? name)
    {
        name = name?.Trim() ?? "";
        if (name.Length is < 2 or > 100)
        {
            throw new InvalidOperationException("Store names must be between 2 and 100 characters.");
        }
        return name;
    }

    private static string NormalizeDescription(string? description)
    {
        description = description?.Trim() ?? "";
        if (description.Length > 1000)
        {
            throw new InvalidOperationException("Store descriptions cannot exceed 1,000 characters.");
        }
        return description;
    }
}
